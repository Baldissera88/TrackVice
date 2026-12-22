namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Threading;
    using System.Windows.Forms;

    public enum SameChoice { Cancel, Use, Separate }

    // The same tenant, share or SCCM server is probably the same customer (3.1.5): what the windows share to find one,
    // to ask, to show two customers that are probably one, and to merge them.
    public static class SameCustomerUi
    {
        // Made-up pairs for screenshots; null in the app.
        public static CustomerLook DemoLook;

        // What this PC knows without asking anyone. A domain is only looked up in what was read before in this session.
        public static CustomerLook Look()
        {
            if (DemoLook != null) return DemoLook;
            CustomerWays ways;
            try { ways = CustomerWaysUi.Load(); }
            catch (Exception) { ways = new CustomerWays(); }
            return CustomerLook.From(new PrefsSettingStore(), ways, delegate (string domain) { return SetupCheck.TenantIds.Of(domain, null); });
        }

        public static CustomerLook ForDemo(CustomerWays ways)
        {
            return CustomerLook.From(new MemorySettingStore(), ways ?? new CustomerWays(), null);
        }

        public static SeparateCustomers Separate()
        {
            try { return SeparateCustomers.Parse(Prefs.Get(SeparateCustomers.Pref, "")); }
            catch (Exception) { return new SeparateCustomers(); }
        }

        public static void KeepSeparate(string a, string b)
        {
            try
            {
                SeparateCustomers s = Separate();
                s.Add(a, b);
                Prefs.Set(SeparateCustomers.Pref, s.Text());
            }
            catch (Exception) { }
        }

        static void ForgetSeparate(string customer)
        {
            try
            {
                SeparateCustomers s = Separate();
                s.Forget(customer);
                string t = s.Text();
                Prefs.Set(SeparateCustomers.Pref, t.Length == 0 ? null : t);
            }
            catch (Exception) { }
        }

        // The customers of the list that are probably one, without the pairs the person said are two.
        public static List<CustomerPair> Pairs(CustomerBook book)
        {
            try { return CustomerMatch.Duplicates(book.All, Look(), Separate()); }
            catch (Exception) { return new List<CustomerPair>(); }
        }

        // What merging the two would do, from what this PC keeps for each.
        public static MergePlan PlanFor(CustomerPair p)
        {
            PrefsSecrets secrets = new PrefsSecrets();
            PrefsSettingStore settings = new PrefsSettingStore();
            CustomerWays ways = CustomerWaysUi.Load();
            KeptFacts a = KeptFacts.Of(p.A.Name, secrets, settings, LocalData.Root, ways, HiddenDevices.Shared);
            KeptFacts b = KeptFacts.Of(p.B.Name, secrets, settings, LocalData.Root, ways, HiddenDevices.Shared);
            return CustomerMerge.Plan(p.A, p.B, a, b, Look());
        }

        // "Merge…" when the two can be merged, "Open" when they stay two.
        public static string ButtonText(MergePlan plan)
        {
            return plan != null && plan.CanMerge ? "Merge\u2026" : "Open";
        }

        // Where a customer is added outside Set up a customer: asks when one with the same tenant, share or SCCM server is
        // there. Null: nothing to ask.
        public static SameCustomer Find(CustomerBook book, Customer candidate, string except)
        {
            try { return CustomerMatch.Find(book.All, candidate, except, Look()); }
            catch (Exception) { return null; }
        }

        public static SameChoice Ask(IWin32Window owner, Theme t, SameCustomer same, string detail)
        {
            using (SameCustomerDialog d = new SameCustomerDialog(t, same, detail))
            {
                d.ShowDialog(owner);
                return d.Choice;
            }
        }

        // The window for two customers that are probably one. Null when nothing changed, else what was done (empty when
        // the person only said that they are two customers).
        public static string Open(IWin32Window owner, Theme t, CustomerBook book, CustomerPair pair)
        {
            bool live = book == CustomerUi.Book;
            MergePlan plan = live ? PlanFor(pair) : CustomerMerge.Plan(pair.A, pair.B, null, null, Look());
            using (MergeCustomersDialog d = new MergeCustomersDialog(t, book, pair, plan, live))
            {
                d.ShowDialog(owner);
                return d.Changed ? d.Done : null;
            }
        }

        // Merges, with everything this PC keeps under the removed name. Returns what was done.
        public static string Merge(CustomerBook book, MergePlan plan)
        {
            Customer inUse = book.Current;
            Customer before = inUse == null ? null : inUse.Copy();
            string done = CustomerMerge.Apply(book, plan, delegate (string from, string to)
            {
                List<string> left = new List<string>();
                if (!CustomerWaysUi.Join(from, to)) left.Add("what was set up for its devices");
                try { HiddenDevices.Shared.Rename(from, to); }
                catch (Exception) { left.Add("its hidden devices"); }
                CustomerLocal.SignInMove signIn = plan.MoveSignIn ? CustomerLocal.SignInMove.Move : plan.DropSignIn ? CustomerLocal.SignInMove.Drop : CustomerLocal.SignInMove.Leave;
                // A store that cannot be read or written half way: what did not move is still under the old name, and
                // the customer stays in the list with it.
                try
                {
                    int kept = CustomerLocal.Join(new PrefsSecrets(), new PrefsSettingStore(), LocalData.Root, from, to, signIn).Count;
                    if (kept > 0) left.Add(kept + (kept == 1 ? " thing" : " things") + " kept on this PC");
                }
                catch (Exception) { left.Add("some of what is kept on this PC"); }
                // What is in memory is read again from the files.
                MainForm.agentNames.Clear();
                MainForm.AgentSeen.Clear();
                return left.Count == 0 ? null : CustomerMatch.List(left) + " could not be moved, so nothing of it was removed.";
            });
            ForgetSeparate(plan.Remove.Name);
            CustomerUi.Edited(before);
            return done;
        }
    }

    // "This is Northwind's tenant." with Use Northwind and Make a separate one.
    sealed class SameCustomerDialog : PageForm
    {
        public SameChoice Choice = SameChoice.Cancel;

        public SameCustomerDialog(Theme t, SameCustomer same, string detail) : base("Same customer?", t)
        {
            Size = new Size(Dpi.S(660), Dpi.S(430));
            FlatButton use = SmallButton(same.UseText, delegate { Choice = SameChoice.Use; Close(); });
            use.Primary = true;
            FlatButton separate = SmallButton(SameCustomer.SeparateText, delegate { Choice = SameChoice.Separate; Close(); });
            Add(new StatusCard(StatusCard.Kinds.Waiting, same.Title, string.IsNullOrEmpty(detail) ? same.Detail : detail, use, separate));
            Add(new SettingRow(Glyphs2.Device, same.Existing.Name, CustomerUi.Summary(same.Existing), null));
            bClose.Text = "Cancel";
            bClose.Primary = false;
            bClose.ApplyTheme(t);
            // Enter takes the default: the customer that is there.
            KeyDown += delegate (object s, KeyEventArgs e)
            {
                if (e.KeyCode != Keys.Enter) return;
                e.Handled = e.SuppressKeyPress = true;
                Choice = SameChoice.Use;
                Close();
            };
            Shown += delegate { use.Focus(); };
        }
    }

    // Two customers that use the same tenant, share or SCCM server: what each has, and Merge when nothing collides.
    sealed class MergeCustomersDialog : PageForm
    {
        public const string Shot = "merge-customers";
        public bool Changed;
        readonly CustomerBook book;
        readonly CustomerPair pair;
        readonly MergePlan plan;
        readonly bool live;
        readonly FooterNote note = new FooterNote();

        public MergeCustomersDialog(Theme t, CustomerBook book, CustomerPair pair, MergePlan plan, bool live) : base("Same customer?", t)
        {
            this.book = book;
            this.pair = pair;
            this.plan = plan;
            this.live = live;
            Size = new Size(Dpi.S(760), Dpi.S(640));
            note.Dock = DockStyle.Fill;
            footer.Controls.Add(note);
            note.BringToFront();
            note.ApplyTheme(t);
            Add(new SectionTitle(pair.Line));
            Add(new SettingRow(Glyphs2.Device, pair.A.Name, CustomerUi.Summary(pair.A), null));
            Add(new SettingRow(Glyphs2.Device, pair.B.Name, CustomerUi.Summary(pair.B), null));
            FlatButton both = SmallButton("They are two customers", delegate { KeepBoth(); });
            both.AccessibleDescription = "The line about " + pair.A.Name + " and " + pair.B.Name + " is not shown again";
            if (plan.CanMerge)
            {
                string keep = plan.Keep.Name, gone = plan.Remove.Name;
                FlatButton merge = SmallButton("Merge " + gone + " into " + keep, delegate { Merge(); });
                merge.Primary = true;
                System.Text.StringBuilder b = new System.Text.StringBuilder();
                foreach (string j in plan.Joined) b.Append("\u2022 " + j + "\n");
                b.Append(gone + " is removed from your list. Nothing is changed in Intune, in Azure, on a share or on a site. The list of customers as it is now is kept as a backup on this PC first.");
                Add(new StatusCard(StatusCard.Kinds.Note, "Merge them into one: " + keep, b.ToString(), merge, both));
            }
            else
            {
                System.Text.StringBuilder b = new System.Text.StringBuilder();
                b.Append("TrackVice does not merge them, so nothing can be lost:\n");
                foreach (string c in plan.Collisions) b.Append("\u2022 " + c + "\n");
                bool places = false;
                foreach (string c in plan.Collisions) if (c.StartsWith("Where devices send their progress", StringComparison.Ordinal)) places = true;
                b.Append(places
                    ? "One entry holds one place for devices to send their progress to. A customer that uses two places stays two entries: choose They are two customers, and this line is not shown again."
                    : "When they really are one customer, edit one of them in Manage customers so that the two no longer differ, or remove the one you do not use.");
                Add(new StatusCard(StatusCard.Kinds.Note, "They stay two customers", b.ToString(), both));
            }
        }

        void KeepBoth()
        {
            if (!live) { note.Say("These are made-up customers. Nothing is changed.", false); return; }
            SameCustomerUi.KeepSeparate(pair.A.Name, pair.B.Name);
            Changed = true;
            Close();
        }

        void Merge()
        {
            if (!live) { note.Say("These are made-up customers. Nothing is changed.", false); return; }
            try
            {
                // What is kept may have changed since the window opened: the plan is made again, and must still hold.
                Customer a = book.Find(pair.A.Name), b = book.Find(pair.B.Name);
                if (a == null || b == null) { note.Say("One of the two is not in the list any more.", true); return; }
                CustomerPair now = new CustomerPair();
                now.A = a; now.B = b;
                MergePlan fresh = SameCustomerUi.PlanFor(now);
                if (!fresh.CanMerge || fresh.Keep.Name != plan.Keep.Name || fresh.Joined.Count != plan.Joined.Count)
                {
                    note.Say("Something changed since this window opened. Close it and open it again.", true);
                    return;
                }
                string done = SameCustomerUi.Merge(book, fresh);
                Changed = true;
                Done = done;
                Close();
            }
            catch (Exception ex) { note.Say(ex.Message, true); }
        }

        // What was done, for the status line of the window that opened this one.
        public string Done = "";

        // Made-up customers: --page merge-customers, --select collide for two that stay two.
        public static Form ForShot(Theme t, string select)
        {
            CustomerBook b = SameDemo.Book();
            CustomerLook look = SameDemo.Look();
            // --select ask: the question of Add by hand, for a customer typed with Northwind's tenant.
            if (select == "ask")
            {
                Customer typed = new Customer();
                typed.Name = "Northwind Traders";
                typed.Tenant = SameDemo.Tenant;
                typed.SccmServer = "NW-CM02";
                SameCustomer same = CustomerMatch.Find(b.All, typed, null, look);
                JoinPlan join = CustomerMerge.Join(same.Existing, typed, look, false);
                return new SameCustomerDialog(t, same, same.Existing.Name + " is in your list already. Use it, and it gets: " + join.FillsText
                    + ". Make a separate one only when they really are two customers, such as test and production.");
            }
            List<CustomerPair> pairs = CustomerMatch.Duplicates(b.All, look, null);
            bool collide = select == "collide";
            // --select signout: both keep an Intune sign-in to one tenant, so the window says which one is signed out.
            bool signOut = select == "signout";
            foreach (CustomerPair p in pairs)
            {
                MergePlan plan = CustomerMerge.Plan(p.A, p.B, SameDemo.Kept(p.A.Name, signOut), SameDemo.Kept(p.B.Name, signOut), look);
                if (plan.CanMerge != collide) return new MergeCustomersDialog(t, b, p, plan, false);
            }
            throw new InvalidOperationException("The demo has no such pair.");
        }
    }

    // Made-up customers with two pairs: one that can be merged and one that stays two.
    static class SameDemo
    {
        public const string Tenant = DemoWizardWeb.TenantId;

        public static CustomerBook Book()
        {
            CustomerBook b = CustomerBook.Demo();
            foreach (Customer c in Customers()) b.Add(c);
            return b;
        }

        // Northwind (storage in its Azure), Northwind TS (a share, the same tenant), Default (only the SCCM server that
        // Northwind TS uses) and Tailspin Toys (read from Intune only).
        public static List<Customer> Customers()
        {
            List<Customer> l = new List<Customer>();
            Customer n = new Customer();
            n.Name = "Northwind";
            n.Tenant = Tenant;
            n.AgentLocation = "https://stnorthwindtv01.blob.core.windows.net/trackvice?sv=2024-11-04&sp=rl&sig=made-up";
            n.KeepDays = 90;
            l.Add(n);
            Customer ts = new Customer();
            ts.Name = "Northwind TS";
            ts.Tenant = Tenant;
            ts.AgentLocation = @"\\NW-FS01\TrackVice$\Northwind";
            ts.SccmServer = "NW-CM01";
            l.Add(ts);
            Customer d = new Customer();
            d.Name = CustomerBook.DefaultName;
            d.SccmServer = "nw-cm01";
            d.SccmSite = "NW1";
            l.Add(d);
            Customer t = new Customer();
            t.Name = "Tailspin Toys";
            t.Tenant = "tailspintoys.onmicrosoft.com";
            l.Add(t);
            return l;
        }

        public static CustomerLook Look()
        {
            return SameCustomerUi.ForDemo(null);
        }

        // Manage customers with the same made-up customers.
        public static Form CustomersShot(Theme t)
        {
            CustomerWaysUi.DemoWays = new CustomerWays();
            // As on a PC without Hosted storage: no Own web server button.
            CustomersPage.DemoNoHosted = true;
            return new CustomersPage(t, Book());
        }

        // Northwind TS has its task sequence recorded; the others keep nothing of their own.
        public static KeptFacts Kept(string name, bool signedIn)
        {
            KeptFacts k = new KeptFacts();
            if (signedIn && (name == "Northwind TS" || name == CustomerBook.DefaultName))
            {
                k.SignIn = true;
                k.SignInTenantId = Tenant;
                k.SignInAccount = name == "Northwind TS" ? "anna@northwind.example" : "admin@northwind.example";
            }
            if (name == "Northwind TS") k.Things.Add("what was set up for its devices (Intune, task sequence)");
            if (name == "Northwind") k.Things.Add("the customer code");
            return k;
        }
    }

    // On the Customers page of the new layout, under the head: one quiet line for each two customers that are probably
    // one, with Merge… or Open.
    public sealed class SameCustomerLines : Panel, IThemed
    {
        public const int MaxLines = 3;
        readonly List<Label> texts = new List<Label>();
        readonly List<FlatButton> buttons = new List<FlatButton>();
        Label more;
        Theme T = Theme.Light();
        public Action<CustomerPair> Opened;

        public SameCustomerLines()
        {
            Dock = DockStyle.Top;
            Height = 0;
            AccessibleName = "Customers that are probably one";
        }

        // plans: for each pair, what merging would do (null: not known, the button reads Open).
        public void Set(List<CustomerPair> pairs, List<MergePlan> plans)
        {
            SuspendLayout();
            foreach (Control c in new List<Control>(texts.ToArray())) { Controls.Remove(c); c.Dispose(); }
            foreach (Control c in new List<Control>(buttons.ToArray())) { Controls.Remove(c); c.Dispose(); }
            if (more != null) { Controls.Remove(more); more.Dispose(); more = null; }
            texts.Clear();
            buttons.Clear();
            int n = pairs == null ? 0 : Math.Min(pairs.Count, MaxLines);
            for (int i = 0; i < n; i++)
            {
                CustomerPair p = pairs[i];
                Label l = Line(p.Line);
                texts.Add(l);
                Controls.Add(l);
                FlatButton b = new FlatButton(SameCustomerUi.ButtonText(plans != null && i < plans.Count ? plans[i] : null), null);
                b.Compact = true;
                b.Outline = true;
                b.AutoWidth();
                b.Height = Dpi.S(26);
                b.AccessibleName = b.Text.TrimEnd('\u2026') + ": " + p.A.Name + " and " + p.B.Name;
                b.Click += Safe.Wrap(delegate { if (Opened != null) Opened(p); });
                b.ApplyTheme(T);
                buttons.Add(b);
                Controls.Add(b);
            }
            if (pairs != null && pairs.Count > n)
            {
                more = Line("And " + (pairs.Count - n) + " more: see Manage customers.");
                Controls.Add(more);
            }
            ResumeLayout(false);
            Place();
        }

        Label Line(string text)
        {
            Label l = new Label();
            l.AutoSize = false;
            l.AutoEllipsis = true;
            l.UseMnemonic = false;
            l.Font = Fonts.Small;
            l.Text = text;
            l.TextAlign = ContentAlignment.MiddleLeft;
            l.BackColor = T.Bg;
            l.ForeColor = T.Text2;
            return l;
        }

        public void ApplyTheme(Theme t)
        {
            T = t;
            BackColor = t.Bg;
            foreach (Label l in texts) { l.BackColor = t.Bg; l.ForeColor = t.Text2; }
            if (more != null) { more.BackColor = t.Bg; more.ForeColor = t.Text2; }
            foreach (FlatButton b in buttons) b.ApplyTheme(t);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Place();
        }

        bool placing;

        void Place()
        {
            if (placing) return;
            placing = true;
            try
            {
                int x = Dpi.S(32), row = Dpi.S(32), y = 0, right = Math.Max(x + Dpi.S(120), Width - Dpi.S(32));
                for (int i = 0; i < texts.Count; i++)
                {
                    FlatButton b = buttons[i];
                    int want = Draw.Measure(texts[i].Text, Fonts.Small).Width + Dpi.S(8);
                    int w = Math.Min(want, right - x - b.Width - Dpi.S(10));
                    texts[i].SetBounds(x, y, Math.Max(Dpi.S(60), w), row);
                    b.Location = new Point(texts[i].Right + Dpi.S(10), y + (row - b.Height) / 2);
                    y += row;
                }
                if (more != null) { more.SetBounds(x, y, right - x, row); y += row; }
                int h = y == 0 ? 0 : y + Dpi.S(8);
                if (Height != h) Height = h;
            }
            finally { placing = false; }
        }
    }

    sealed partial class SetupWizardDialog
    {
        // Add the agent, from the card of a customer that is read from Intune only: Set up a customer for that customer,
        // with customer storage chosen and its name filled in. A setup of this customer that was started goes on.
        public static SetupWizardDialog ForAgent(Theme t, Customer c)
        {
            bool fresh;
            SetupWizardState s = AddAgent.For(c, SetupWizardState.Parse(Prefs.Get(SetupWizard.StatePref, "")), DateTime.UtcNow, out fresh);
            SetupWizardDialog d = new SetupWizardDialog(t, s, CustomerUi.Book, YourStorageUi.Web, YourStorageUi.Secrets, YourStorageUi.Keys, AddCustomerUi.ScriptFolder, false);
            // A new run is no "welcome back".
            if (fresh && d.resumed) { d.resumed = false; d.Rebuild(); d.Nav(); }
            return d;
        }

        // The demo of it: Tailspin Toys, read from Intune so far, at the step the window opens on.
        static SetupWizardDialog ForDemoAgent(Theme t)
        {
            CustomerBook b = SameDemo.Book();
            bool fresh;
            SetupWizardState s = AddAgent.For(b.Find("Tailspin Toys"), null, DateTime.UtcNow, out fresh);
            SignIns.Clear();
            SetupWizardDialog d = new SetupWizardDialog(t, s, b, new DemoWizardWeb(), new MemorySecrets(), new MemoryKeyStore(), AddCustomerUi.ScriptFolder, true);
            d.resumed = false;
            d.Rebuild();
            d.Nav();
            d.note.Say("", false);
            return d;
        }

        // ---------- the same tenant or share is probably the same customer ----------

        // Set when the person said that the customer Default, with only an SCCM server, is not the one being set up.
        const string DefaultSeparatePref = "Customers.DefaultSeparate";

        // The customer that would be added now, said to be a separate one: "tenant|share".
        string sameSeparate = "";
        // The customer the card on the page names, or empty.
        string sameShown = "";

        CustomerLook WizardLook()
        {
            return demo ? SameCustomerUi.ForDemo(null) : SameCustomerUi.Look();
        }

        // What is known of the customer before it has a name: the tenant of the sign-in, or the one typed, and the share.
        Customer SameCandidate()
        {
            Customer c = new Customer();
            string tid = run.UsesSignedTenant ? SignedTenantId() : "";
            c.Tenant = tid.Length > 0 ? tid : state.Tenant.Length > 0 ? state.Tenant : tenantBoxShown ? tTenant.Text.Trim() : "";
            if (Dest == SetupDestinations.Share) c.AgentLocation = state.Share;
            return c;
        }

        // The same for every tenant typed while the question stands: it is asked once for a setup.
        string SameKey(Customer c)
        {
            return (run.UsesSignedTenant ? KeptSignIn.Norm(c.Tenant) : "") + "|" + CustomerMatch.ShareKey(c.AgentLocation);
        }

        // The customer of the list that this one probably is, or null: none, the name typed is that customer's or
        // another customer's already, the customer of this setup is saved, or the person said it is a separate one.
        SameCustomer SameFind()
        {
            if (state.Step != SetupWizard.Customer || state.CustomerDone || state.AddOnly) return null;
            string typed = tName.Text.Trim();
            Customer cand = SameCandidate();
            if (sameSeparate.Length > 0 && sameSeparate == SameKey(cand)) return null;
            SameCustomer s;
            try
            {
                CustomerLook look = WizardLook();
                List<Customer> all = book.All;
                s = CustomerMatch.Find(all, cand, null, look);
                // Default, made by a connection to an SCCM server: offered until the person once said it is another customer.
                if (s == null && (demo || !Prefs.GetBool(DefaultSeparatePref, false))) s = CustomerMatch.Placeholder(all, look);
            }
            catch (Exception) { return null; }
            if (s == null) return null;
            if (typed.Length > 0 && book.Find(typed) != null) return null;
            return s;
        }

        // On the Customer step, above the name: "This is Northwind's tenant." Use Northwind / Make a separate one.
        void SameCard(List<Control> l)
        {
            SameCustomer s = SameFind();
            sameShown = s == null ? "" : s.Existing.Name;
            if (s == null) return;
            string name = s.Existing.Name;
            FlatButton use = SmallButton(s.UseText, delegate
            {
                tName.Text = name;
                Rebuild();
                Nav();
                if (bNext.CanFocus) bNext.Focus();
            });
            use.Primary = true;
            bool placeholder = s.Placeholder;
            FlatButton separate = SmallButton(SameCustomer.SeparateText, delegate
            {
                if (placeholder && !demo) Prefs.SetBool(DefaultSeparatePref, true);
                sameSeparate = SameKey(SameCandidate());
                Rebuild();
                Nav();
                if (tName.CanFocus) { tName.Focus(); tName.SelectAll(); }
            });
            l.Add(new StatusCard(StatusCard.Kinds.Waiting, s.Title, s.Detail, use, separate));
        }

        // The question is on the page and not answered: the main button waits for it.
        bool SameAsked
        {
            get { return state.Step == SetupWizard.Customer && sameShown.Length > 0; }
        }

        // True when the card on the page is not the one that belongs there any more: the name or the tenant was typed over.
        bool SameStale()
        {
            if (state.Step != SetupWizard.Customer) { sameShown = ""; return false; }
            SameCustomer s = SameFind();
            return (s == null ? "" : s.Existing.Name) != sameShown;
        }

        // The tenants of the customers in the list that are kept as a domain are looked up once, away from the window, so
        // that a customer kept with its domain is found by the tenant ID of the sign-in. Nothing is asked in the demo.
        bool tenantsAsked;

        void LearnTenants()
        {
            if (tenantsAsked || demo) return;
            tenantsAsked = true;
            List<string> domains = new List<string>();
            foreach (Customer c in book.All)
            {
                string t = KeptSignIn.Norm(c.Tenant);
                if (t.Length == 0 || GraphClient.IsGuid(t) || domains.Contains(t) || domains.Count >= 12) continue;
                if (SetupCheck.TenantIds.Of(t, null) == null) domains.Add(t);
            }
            if (domains.Count == 0) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool any = false;
                foreach (string d in domains)
                {
                    try { if (SetupCheck.TenantIds.Of(d, delegate (string x) { return SetupWizard.TenantIdOf(web, x); }) != null) any = true; }
                    catch (Exception) { }
                }
                if (any) BeginInvokeSafe(delegate { if (!IsDisposed && !busy && state.Step == SetupWizard.Customer && SameStale()) { Rebuild(); Nav(); } });
            });
        }

        // ---------- the name fills itself ----------

        // The name and domain of the tenant of the Intune sign-in, as SetupWizard.TenantName gives it, or empty.
        string tenantFull = "";
        // The tenant ID of the sign-in that name was read with.
        string tenantNameOf = "";

        // A name read with an earlier sign-in, to another tenant, is not the name of this one.
        void DropOtherTenantName()
        {
            if (tenantFull.Length == 0 && tenantLabel.Length == 0) return;
            if (CustomerNameIdea.OfTenant("x", tenantNameOf, SignedTenantId()).Length > 0) return;
            tenantFull = tenantLabel = "";
        }

        // The name this window put in the box: it is replaced by a better one only while the person has not typed another.
        string suggested = "";
        bool tenantReading;

        // Reads the tenant's name away from the window, and puts it in the name box when that is empty or still holds
        // what this window put there.
        void ReadTenantName()
        {
            DropOtherTenantName();
            if (tenantReading || tenantFull.Length > 0 || !IntuneReady || !run.UsesSignedTenant || state.Customer.Length > 0) return;
            WebSignIn g = graphIn;
            string tid = SignedTenantId();
            if (demo)
            {
                try { tenantFull = SetupWizard.TenantName(web, g.Token()) ?? ""; }
                catch (Exception) { tenantFull = ""; }
                tenantNameOf = tid;
                TakeSuggested();
                return;
            }
            tenantReading = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string got = null;
                try { got = SetupWizard.TenantName(web, g.Token()); }
                catch (Exception) { got = null; }
                tenantReading = false;
                if (got == null) return;
                BeginInvokeSafe(delegate
                {
                    if (IsDisposed || !ReferenceEquals(g, graphIn)) return;
                    tenantFull = got;
                    tenantNameOf = tid;
                    TakeSuggested();
                });
            });
        }

        void TakeSuggested()
        {
            if (state.Step != SetupWizard.Customer || busy) return;
            string now = tName.Text.Trim();
            if (now.Length > 0 && now != suggested) return;
            string s = SuggestedName();
            if (s.Length > 0 && s != now) tName.Text = s;
        }

        // The demo of the question: Northwind is in the list with the tenant of the sign-in, or with the share.
        void DemoSame()
        {
            Customer n = new Customer();
            n.Name = "Northwind";
            if (Dest == SetupDestinations.Share) n.AgentLocation = state.Share;
            else
            {
                n.Tenant = DemoWizardWeb.TenantId;
                n.AgentLocation = "https://stnorthwindtv01.blob.core.windows.net/trackvice?sv=2024-11-04&sp=rl&sig=made-up";
            }
            if (book.Find(n.Name) == null) book.Add(n);
            Rebuild();
            Nav();
        }

        // ---------- a page longer than the window ----------

        // The page the window opens on is measured once it shows: a window opened on a long step is made higher at once.
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            GrowToFit();
        }

        // ---------- the Advanced menu ----------

        bool plainDemo;

        // --select where-plain: the first page on a PC without Hosted storage and without the older ways.
        static SetupWizardDialog ForDemoPlain(SetupWizardDialog d)
        {
            d.plainDemo = true;
            d.Rebuild();
            d.Nav();
            return d;
        }

        string AdvancedText()
        {
            List<string> l = new List<string>();
            l.Add("the task sequence step");
            if (ReceiverOffered()) l.Add("your own web server");
            l.Add("Publish agent update");
            if (run.HostedOffered) l.Add("Hosted storage");
            return "One window per step: " + CustomerMatch.List(l) + ".";
        }

        // Your own web server needs Hosted storage on this PC: it is offered only where that is set up (3.1.5).
        bool ReceiverOffered()
        {
            if (demo) return !plainDemo;
            try { return OldWays.ReceiverOffered(YourStorageUi.Load() != null); }
            catch (Exception) { return false; }
        }

        // The Advanced row of the first page shows when its menu holds more than the two entries that every PC has in
        // the Customers menu, on a customer's card and in the search (Ctrl+K): the task sequence agent and Publish agent update.
        bool AdvancedShown()
        {
            // The demo shows the row, as a PC with Hosted storage has it; --select where-plain shows a PC without.
            if (demo) return !plainDemo;
            List<Customer> saved = new List<Customer>();
            try { saved = CustomerUi.Book.All; } catch (Exception) { }
            bool hostedSet = false;
            try { hostedSet = YourStorageUi.Load() != null; } catch (Exception) { }
            return OldWays.AdvancedShown(run.HostedOffered, hostedSet, saved);
        }
    }

    public sealed partial class MainForm
    {
        // Add the agent, for a customer that is read from Intune so far.
        void OpenAddAgent(Customer c)
        {
            if (c == null) return;
            if (!AddAgent.Offered(c)) { Status(c.Name + " has storage already."); return; }
            // Another customer's setup that is not finished would be replaced: asked first, and No keeps it.
            string replaces = null;
            try { replaces = AddAgent.Replaces(c, SetupWizardState.Parse(Prefs.Get(SetupWizard.StatePref, ""))); }
            catch (Exception) { replaces = null; }
            if (replaces != null && MessageBox.Show(this, replaces, CustomerCards.AddAgentText, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            OpenSetupWizard(delegate { return SetupWizardDialog.ForAgent(theme, c); });
        }

        // The window for two customers that are probably one; the status line says what was done.
        void OpenSameCustomers(CustomerPair p)
        {
            if (p == null) return;
            string done = SameCustomerUi.Open(this, theme, CustomerUi.Book, p);
            if (done == null) return;
            if (done.Length > 0) Status(done);
            UpdateSetupBar();
        }
    }
}
