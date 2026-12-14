namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Windows.Forms;

    // Customers > Keep data...: how long the storage in the customer's own Azure keeps sessions and logs, and Live view
    // summaries. Saving sets TrackVice's own lifecycle rules there and keeps the choice with the customer; other rules
    // in the account are never changed.
    sealed class KeepDataDialog : GuideForm
    {
        public const string Shot = "keepdata";
        Customer customer;
        readonly CustomerBook book;
        readonly string account;
        readonly Segmented sDays, sLive;
        readonly FlatButton bArm, bCheck, bSave;
        WebSignIn armIn;
        string armText = "", resultText = "";
        List<CheckLine> checkLines;

        public KeepDataDialog(Theme t, Customer c, CustomerBook book, IWeb web, string account, bool isDemo) : base("Keep data: " + c.Name, t, web, isDemo)
        {
            customer = c;
            this.book = book;
            this.account = account;
            Size = new Size(Dpi.S(820), Dpi.S(640));
            sDays = Kept(new Segmented("30 days", "90 days", "180 days", "1 year"));
            sDays.Selected = Math.Max(0, Array.IndexOf(Retention.SessionChoices, Retention.SessionDays(c)));
            sDays.AccessibleName = "Keep sessions and logs";
            sLive = Kept(new Segmented("7 days", "30 days"));
            sLive.Selected = Math.Max(0, Array.IndexOf(Retention.LiveChoices, Retention.LiveDays(c)));
            sLive.AccessibleName = "Keep Live view summaries";
            bArm = Button("Sign in", delegate { SignInAzure(null); });
            bCheck = Button("Check the rules", delegate { CheckRules(); });
            bCheck.Outline = true;
            bCheck.AutoWidth();
            bSave = Button("Save and set the rules…", delegate { Save(); });
            bSave.Primary = true;
            bSave.AutoWidth();
            Add(body);
            Rebuild();
        }

        // The storage account of a customer with storage in its own Azure, from its customer code. Null otherwise.
        public static string AccountFor(Customer c, ISecretStore secrets)
        {
            if (c == null) return null;
            string code = null;
            try { code = CustomerCodes.Load(secrets, c.Name); } catch (Exception) { code = null; }
            OwnStorage own = null;
            try { own = YourStorageUi.Load(); } catch (Exception) { own = null; }
            return string.IsNullOrEmpty(code) ? null : CustomerStorageRenewal.AccountOf(code, own);
        }

        public static void Open(IWin32Window owner, Theme t, Customer c)
        {
            if (c == null) return;
            using (KeepDataDialog d = new KeepDataDialog(t, c, CustomerUi.Book, YourStorageUi.Web, AccountFor(c, YourStorageUi.Secrets), false)) d.ShowDialog(owner);
        }

        public static KeepDataDialog ForShot(Theme t)
        {
            CustomerBook b = CustomerBook.Demo();
            Customer c = b.Find(LiveViewDemo.Customer).Copy();
            c.KeepDays = 90;
            b.Update(c.Name, c);
            KeepDataDialog d = new KeepDataDialog(t, b.Find(c.Name), b, null, DemoLiveWeb.Account, true);
            d.checkLines = new List<CheckLine>();
            d.checkLines.Add(SetupCheck.KeptRulesLine(d.customer, SetupCheck.PlaceAzure, Retention.Read(Retention.Merge(null, 30, 7, false)), null));
            d.Rebuild();
            return d;
        }

        bool Signed
        {
            get { return demo || (armIn != null && armIn.SignedIn); }
        }

        int ChosenDays
        {
            get { return Retention.SessionChoices[Math.Max(0, Math.Min(Retention.SessionChoices.Length - 1, sDays.Selected))]; }
        }

        int ChosenLive
        {
            get { return Retention.LiveChoices[Math.Max(0, Math.Min(Retention.LiveChoices.Length - 1, sLive.Selected))]; }
        }

        protected override void Build(List<Control> l)
        {
            l.Add(new SectionTitle("Keep data · " + customer.Name));
            if (string.IsNullOrEmpty(account))
            {
                l.Add(new StatusCard(StatusCard.Kinds.Note, "Set in the customer's own Azure only",
                    "Keep data sets the lifecycle rules of a storage account in the customer's Azure, made by Set up a customer. Hosted storage keeps uploads as Settings > Hosted storage and agents says; a file share or your own web server deletes what you set up there."));
                return;
            }
            l.Add(new StatusCard(StatusCard.Kinds.Note, "Kept now: " + Retention.Text(Retention.SessionDays(customer), Retention.LiveDays(customer)),
                resultText.Length > 0 ? resultText : "Saving sets TrackVice's own lifecycle rules in " + account + ": " + Arm.RuleName + ", " + Retention.HistoryRule + " and, with live view, " + LiveViewContract.RuleName + ". Other rules stay as they are.", bCheck, bSave));
            if (checkLines != null)
                foreach (CheckLine c in checkLines)
                {
                    if (c == null) continue;
                    SettingRow r = Row(c.Level == CheckLevel.Good ? Glyphs.Shield : Glyphs.Info, SetupCheck.LevelText(c.Level) + " · " + c.Title, c.Detail, null);
                    r.Marked = c.Level == CheckLevel.Bad || c.Level == CheckLevel.Warn;
                    l.Add(r);
                }
            l.Add(Row(Glyphs2.Clock, "Sessions and logs", "Each device's session and its log zips are deleted this long after their last change. The device list, Statistics and reports reach back as far.", sDays));
            l.Add(Row(Glyphs2.Clock, "Live view summaries", "The short summaries the agents write for live view.", sLive));
            l.Add(Row(Glyphs.Info, "History records", "One small record per finished deployment, kept 13 months, so Statistics and reports reach back a year: device name, profile, times, result and the failed item. No log lines, command lines or user names.", null));
            l.Add(Row(Glyphs.Shield, "User names", Retention.UserNote, null));
            if (!demo)
            {
                bool signed = Signed;
                bArm.Text = signed ? "Signed in" : pending != null && armIn != null ? PendingLabel : "Sign in";
                bArm.Enabled = !signed;
                bArm.AutoWidth();
                l.Add(Row(Glyphs2.Sync, "Sign in to the customer's Azure", armText.Length > 0 ? armText : "Reads and sets the lifecycle rules of " + account + ". Needs Storage Account Contributor on it.", bArm));
            }
        }

        void SignInAzure(Action then)
        {
            if (busy && pending != null) { ShowCode(pending); return; }
            if (busy) return;
            WebSignIn s = SignIns.Get(web, Arm.ClientId, customer.Tenant, Arm.Scope);
            armIn = s;
            SignIn(s, delegate (string text) { armText = text; }, null, then == null ? null : (Action)delegate { BeginInvoke((MethodInvoker)delegate { then(); }); }, delegate { armText = ""; armIn = null; });
        }

        // Runs a step with the account found in the customer's Azure, signing in first when needed.
        void WithAccount(string doing, Action<Arm, AzureAccount> job, Action finished)
        {
            if (busy) return;
            if (!Signed) { SignInAzure(delegate { WithAccount(doing, job, finished); }); return; }
            Work(doing, delegate
            {
                Arm arm = new Arm(web, armIn.Token);
                AzureAccount a = OffboardStorage.Find(arm, account);
                if (a == null) throw new SetupException("The storage account " + account + " is not in the subscriptions your account sees in this tenant. Sign in to the customer's tenant with an account that has Storage Account Contributor on it.");
                job(arm, a);
            }, finished, null);
        }

        void CheckRules()
        {
            if (demo) { note.Say("Reads the lifecycle rules of " + account + " and compares them with the choice.", false); return; }
            RetentionRules got = null;
            WithAccount("Reading the lifecycle rules of " + account + "...", delegate (Arm arm, AzureAccount a) { got = Retention.Read(Retention.ReadRules(arm, a.Id)); }, delegate
            {
                checkLines = new List<CheckLine>();
                checkLines.Add(SetupCheck.KeptRulesLine(customer, SetupCheck.PlaceAzure, got, null));
                resultText = "";
                note.Say("Read the lifecycle rules of " + account + ". Nothing was changed.", false);
                Rebuild();
            });
        }

        void Save()
        {
            int days = ChosenDays, live = ChosenLive;
            string q = "Keep the data of " + customer.Name + " like this?\n\n" + Retention.Text(days, live) + "\n\nIn " + account + " TrackVice sets its lifecycle rules " + Arm.RuleName + " and " + Retention.HistoryRule
                + (customer.LiveOn ? " and " + LiveViewContract.RuleName : "") + ". Other rules stay as they are. Data older than the new days is deleted within a day or two.\n\n" + Retention.UserNote;
            if (demo) { note.Say("Asks first, then sets the rules in " + account + " and keeps the choice with " + customer.Name + ".", false); return; }
            if (MessageBox.Show(this, q, "Keep data", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            bool liveOn = customer.LiveOn;
            WithAccount("Setting the lifecycle rules in " + account + "...", delegate (Arm arm, AzureAccount a) { Retention.Apply(arm, a.Id, days, live, liveOn); }, delegate
            {
                Customer have = book.Find(customer.Name);
                if (have != null)
                {
                    Customer c = have.Copy();
                    c.KeepDays = days == Retention.DefaultSessionDays ? 0 : days;
                    c.LiveKeepDays = live == Retention.DefaultLiveDays ? 0 : live;
                    book.Update(have.Name, c);
                    if (book == CustomerUi.Book) book.Save();
                    customer = book.Find(c.Name);
                }
                checkLines = null;
                resultText = "Set in " + account + ". Other lifecycle rules were kept.";
                note.Say("Saved. " + Retention.Text(days, live), false);
                Rebuild();
            });
        }
    }

    public sealed partial class MainForm
    {
        // Customers > Keep data... for a customer.
        void OpenKeepData(Customer c)
        {
            if (c == null) { Status("Choose a customer first: how long data is kept is set per customer."); return; }
            KeepDataDialog.Open(this, theme, c);
        }
    }
}
