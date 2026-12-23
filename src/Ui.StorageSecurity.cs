namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Windows.Forms;

    // The parts of a guide that read the account key of Hosted storage when it is not kept, and check its security.
    abstract partial class GuideForm
    {
        protected WebSignIn ownIn;
        protected string ownText = "";
        FlatButton bOwnIn;
        string ownTenant = "";

        protected bool OwnSignedIn
        {
            get { return ownIn != null && ownIn.SignedIn; }
        }

        protected SettingRow OwnSignInRow(OwnStorage own, string why)
        {
            ownTenant = own != null ? own.Tenant : "";
            if (bOwnIn == null) bOwnIn = Button("Sign in", delegate { SignInOwn(); });
            bOwnIn.Text = OwnSignedIn ? "Sign in again" : pending != null && ownIn != null ? PendingLabel : "Sign in";
            bOwnIn.AutoWidth();
            bOwnIn.Width += Dpi.S(8);
            return Row(Glyphs2.Sync, "Sign in to Azure", ownText.Length > 0 ? ownText : why, bOwnIn);
        }

        protected void SignInOwn()
        {
            if (busy && pending != null && ownIn != null && !ownIn.SignedIn) { ShowCode(pending); return; }
            if (busy) return;
            WebSignIn s = SignIns.Get(web, Arm.ClientId, ownTenant, Arm.Scope);
            ownIn = s;
            SignIn(s, delegate (string t) { ownText = t; }, null, delegate { OwnSignedInNow(); }, delegate { ownText = ""; ownIn = null; });
        }

        // Called when the sign-in to Azure for Hosted storage is done.
        protected virtual void OwnSignedInNow() { }

        protected Arm OwnArm()
        {
            // The sign-in of the window when the call is made, so a step after a new sign-in uses it.
            Arm a = new Arm(web, delegate
            {
                WebSignIn s = ownIn;
                if (s == null) throw new SetupException("Sign in to Azure first.", 401, OffboardSignIn.Code);
                return s.Token();
            });
            if (demo) a.Pause = delegate { };
            return a;
        }

        // In a running step: Hosted storage with its key, read through the sign-in when it is not kept.
        protected OwnStorage OwnWithKey(OwnStorage own)
        {
            if (own.KeyKept) return own;
            if (!OwnSignedIn) throw new SetupException("Sign in to Azure first. The account key of Hosted storage is not kept on this PC.", 401, OffboardSignIn.Code);
            return StorageFinder.WithKey(OwnArm(), own, DateTime.UtcNow);
        }

        // ---------- security check ----------

        protected SecurityCheck check;

        // Reads the check in a running step. own gets the account's ID, region and the state of the delete rule.
        protected void ReadSecurity(Arm arm, OwnStorage own, AzureAccount account)
        {
            AzureAccount a = account ?? StorageFinder.Locate(arm, own);
            SecurityCheck c = new StorageSecurity(arm).Read(a);
            own.Id = a.Id ?? own.Id;
            if (!string.IsNullOrEmpty(a.Location)) own.Region = a.Location;
            own.RuleDays = c.RuleThere ? c.RuleDays : 0;
            check = c;
        }

        protected void AddSecurityRows(List<Control> l, OwnStorage own, Func<Arm> arm, ISecretStore secrets)
        {
            if (check == null) return;
            l.Add(new SectionTitle("Security of " + check.Account.Name));
            l.Add(Row(Glyphs.Info, "Before a change", "The account may also be used for other things. TrackVice asks before each change, changes only that setting, and never changes network rules or keys.", null));
            foreach (SecurityItem i in check.Items(own.RetentionDays))
            {
                SecurityItem one = i;
                if (i.Ok || i.Info)
                {
                    SettingRow r = Row(Glyphs.Shield, i.Title, i.Line, null);
                    r.Value = i.Info ? (check.SharedKeyOn ? "On" : "Off") : "In order";
                    l.Add(r);
                    continue;
                }
                FlatButton b = SmallButton(i.Button, delegate { FixSecurity(one, own, arm, secrets); });
                l.Add(Row(Glyphs.Shield, i.Title, i.Line, b));
            }
        }

        void FixSecurity(SecurityItem item, OwnStorage own, Func<Arm> arm, ISecretStore secrets)
        {
            if (busy || check == null) return;
            AzureAccount a = check.Account;
            string q = "Change the storage account " + a.Name + ": " + item.Change + "?\n\nThe account may also be used for other things. Only this setting is changed.";
            if (!demo && MessageBox.Show(this, q, "Check security", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            Arm api = arm();
            int days = own.RetentionDays;
            Work("Changing " + a.Name + "...", delegate
            {
                new StorageSecurity(api).Fix(a, item.Id, days);
                ReadSecurity(api, own, a);
            }, delegate { SaveOwn(own, secrets); note.Say(item.Title + ": changed.", false); }, null);
        }

        // Saves what the check found, keeping the key as it is kept now.
        protected void SaveOwn(OwnStorage found, ISecretStore secrets)
        {
            if (demo) return;
            OwnStorage kept = OwnStorage.Load(secrets);
            if (kept == null || kept.Account != found.Account) return;
            kept.Id = found.Id;
            kept.Region = found.Region;
            kept.RuleDays = found.RuleDays;
            kept.Save(secrets);
        }
    }

    // Settings > Agents and updates > Check security: sign in to Azure, read the account, and fix one setting at a time.
    sealed class StorageSecurityDialog : GuideForm
    {
        readonly ISecretStore secrets;
        readonly OwnStorage own;
        readonly FlatButton bAgain;

        public StorageSecurityDialog(Theme t, IWeb web, ISecretStore secrets, bool isDemo) : base("Check security", t, web, isDemo)
        {
            this.secrets = secrets;
            own = OwnStorage.Load(secrets);
            Size = new Size(Dpi.S(860), Dpi.S(800));
            bAgain = Button("Check again", delegate { Check(); });
            Add(body);
            Rebuild();
        }

        public static StorageSecurityDialog ForLive(Theme t)
        {
            StorageSecurityDialog d = new StorageSecurityDialog(t, YourStorageUi.Web, YourStorageUi.Secrets, false);
            d.Shown += delegate
            {
                OwnStorage own = OwnStorage.Load(YourStorageUi.Secrets);
                if (SignIns.Has(d.web, Arm.ClientId, own != null ? own.Tenant : "", Arm.Scope)) d.SignInOwn();
            };
            return d;
        }

        public static StorageSecurityDialog ForDemo(Theme t)
        {
            StorageSecurityDialog d = new StorageSecurityDialog(t, new DemoStorageWeb(true), YourStorageUi.DemoSecrets(), true);
            d.SignInOwn();
            d.note.Say("", false);
            return d;
        }

        protected override void Build(List<Control> l)
        {
            l.Add(new SectionTitle("Check security"));
            if (own == null)
            {
                l.Add(Row(Glyphs.Info, "Hosted storage is not set up", "Set it up in Settings > Agents and updates first.", null));
                return;
            }
            l.Add(Row(Glyphs.Info, "What this does", "Reads the storage account " + own.Account + " through Azure: anonymous blob access, HTTPS only, the minimum TLS version, soft delete of blobs and containers, and the lifecycle rule that deletes old uploads. Reading changes nothing. A setting that is not in order has a button that changes only that setting, after you confirm.", null));
            l.Add(OwnSignInRow(own, "In your browser, as an account with Storage Account Contributor on " + own.Account + "."));
            if (check != null)
            {
                AddSecurityRows(l, own, OwnArm, secrets);
                l.Add(Row(Glyphs2.Sync, "Check again", "Reads the account again.", bAgain));
            }
        }

        protected override void Nav()
        {
            // A sign-in that has just finished reads the account once.
            if (!busy && OwnSignedIn && check == null && !checking) Check();
        }

        bool checking;

        void Check()
        {
            if (busy || !OwnSignedIn || own == null) return;
            checking = true;
            Arm arm = OwnArm();
            Work("Reading " + own.Account + "...", delegate { ReadSecurity(arm, own, null); }, delegate { checking = false; SaveOwn(own, secrets); }, delegate { checking = false; });
        }
    }

    // Remove a customer: the guided removal of Remove everything (OffboardDialog). It reads what TrackVice made for the
    // customer, shows it with a switch per item, asks for the name, then stops every link first and forgets it last.
    sealed class RemoveCustomerDialog : OffboardDialog
    {
        public RemoveCustomerDialog(Theme t, Customer c, CustomerBook book, IWeb web, ISecretStore secrets, bool isDemo) : base(t, c, book, web, secrets, isDemo)
        {
        }

        // --page removecustomer: the plan of the made-up customer, read. --select confirm or result shows the next pages.
        public static RemoveCustomerDialog ForDemo(Theme t)
        {
            return ForDemo(t, "plan");
        }

        // --select signin: the plan before any sign-in, the steps waiting for them. --select result-signin: a step that
        // failed because its sign-in expired, with Sign in next to it.
        public static RemoveCustomerDialog ForDemo(Theme t, string select)
        {
            DemoOffboardWeb w = new DemoOffboardWeb();
            CustomerBook b = CustomerBook.Demo();
            MemorySecrets sec = new MemorySecrets();
            DemoOffboardVault vault = new DemoOffboardVault();
            OffboardContext x = OffboardDemo.Context(w, b, sec, new MemorySettingStore(), OffboardDemo.Site(), YourStorageUi.DemoKeys());
            if (select == "signin") OffboardDemo.UseVault(x, vault);
            else OffboardDemo.SignedIn(x, vault);
            RemoveCustomerDialog d = new RemoveCustomerDialog(t, b.Find(OffboardDemo.Customer), b, w, sec, true);
            d.UseDemo(x, w, string.IsNullOrEmpty(select) ? "plan" : select);
            return d;
        }
    }

    // A choice with a title and a description, as a card. Cards in one group work like option buttons.
    sealed class ChoiceCard : FlatControl, IMeasured
    {
        public string Title = "", Desc = "";
        bool chosen;
        public List<ChoiceCard> Group;
        public event EventHandler Chosen;

        public ChoiceCard(string title, string desc)
        {
            Title = title;
            Desc = desc;
            TabStop = true;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.RadioButton;
            AccessibleName = title;
            AccessibleDescription = desc;
        }

        public bool IsChosen
        {
            get { return chosen; }
            set { chosen = value; AccessibleName = Title + (value ? ", selected" : "") + (Later ? ", " + Features.ComingLater.ToLowerInvariant() : ""); Invalidate(); }
        }

        // Shown but not offered yet: greyed out with the label Coming later after the title. It cannot be chosen, with
        // the mouse or the keyboard, and Tab goes past it.
        public bool Later
        {
            get { return !Enabled; }
            set
            {
                Enabled = !value;
                TabStop = !value;
                Cursor = value ? Cursors.Default : Cursors.Hand;
                if (value) { chosen = false; hover = down = false; }
                IsChosen = chosen;
            }
        }

        int TextW(int width)
        {
            return Math.Max(Dpi.S(80), width - Dpi.S(56) - Dpi.S(20));
        }

        public int Measure(int width)
        {
            return Dpi.S(14) + Fonts.UiSemibold.Height + Dpi.S(4) + Draw.WrapHeight(Desc, Fonts.Small, TextW(width)) + Dpi.S(14);
        }

        void Choose()
        {
            if (Later) return;
            if (Group != null) foreach (ChoiceCard c in Group) c.IsChosen = c == this;
            else IsChosen = true;
            if (Chosen != null) Chosen(this, EventArgs.Empty);
        }

        protected override void OnClick(EventArgs e)
        {
            Focus();
            Choose();
            base.OnClick(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space) { e.Handled = true; Choose(); }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Bg);
            if (Later) { PaintLater(g); return; }
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Shapes.Fill(g, r, Dpi.S(7), chosen ? Theme.Mix(T.Card, T.Accent, T.IsDark ? 0.12f : 0.06f) : hover ? T.Hover : T.Card);
            Shapes.Stroke(g, r, Dpi.S(7), chosen ? T.Accent : T.Divider, chosen ? Math.Max(1f, Dpi.S(1.5f)) : 1f);
            int d = Dpi.S(18);
            int cy = Dpi.S(14) + Fonts.UiSemibold.Height / 2;
            RectangleF dot = new RectangleF(Dpi.S(20), cy - d / 2f, d, d);
            using (Pen p = new Pen(chosen ? T.Accent : T.Text2, Math.Max(1f, Dpi.S(1.5f)))) g.DrawEllipse(p, dot);
            if (chosen)
            {
                float k = d * 0.5f;
                using (SolidBrush b = new SolidBrush(T.Accent)) g.FillEllipse(b, dot.X + (d - k) / 2f, dot.Y + (d - k) / 2f, k, k);
            }
            int tx = Dpi.S(56), tw = TextW(Width);
            Draw.Text(g, Title, Fonts.UiSemibold, new Rectangle(tx, Dpi.S(14), tw, Fonts.UiSemibold.Height + 2), T.Text, Draw.Line);
            int y = Dpi.S(14) + Fonts.UiSemibold.Height + Dpi.S(4);
            Draw.Text(g, Desc, Fonts.Small, new Rectangle(tx, y, tw, Height - y), T.Text2, Draw.Wrap);
            if (Focused && ShowFocusCues) Shapes.Stroke(g, RectangleF.Inflate(r, -2, -2), Dpi.S(6), T.Text, 1f);
        }

        // Dimmed: no hover, no dot inside the ring, soft text, and the label after the title.
        void PaintLater(Graphics g)
        {
            Color bg = Parent != null ? Parent.BackColor : T.Bg;
            Color dim = Theme.Mix(T.Text2, bg, 0.35f);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Shapes.Fill(g, r, Dpi.S(7), Theme.Mix(T.Card, bg, 0.5f));
            Shapes.Stroke(g, r, Dpi.S(7), T.Divider, 1f);
            int d = Dpi.S(18);
            int cy = Dpi.S(14) + Fonts.UiSemibold.Height / 2;
            RectangleF dot = new RectangleF(Dpi.S(20), cy - d / 2f, d, d);
            using (Pen p = new Pen(Theme.Mix(T.Divider, bg, 0.2f), Math.Max(1f, Dpi.S(1.5f)))) g.DrawEllipse(p, dot);
            int tx = Dpi.S(56), tw = TextW(Width);
            int titleW = Math.Min(tw, Draw.Measure(Title, Fonts.UiSemibold).Width);
            Draw.Text(g, Title, Fonts.UiSemibold, new Rectangle(tx, Dpi.S(14), tw, Fonts.UiSemibold.Height + 2), Theme.Mix(T.Text, bg, 0.45f), Draw.Line);
            LaterLabel.Paint(g, T, bg, tx + titleW + Dpi.S(10), cy);
            int y = Dpi.S(14) + Fonts.UiSemibold.Height + Dpi.S(4);
            Draw.Text(g, Desc, Fonts.Small, new Rectangle(tx, y, tw, Height - y), dim, Draw.Wrap);
        }
    }

    // The small label "Coming later" on what is shown but not offered yet: a pill with soft text, centred on cy.
    static class LaterLabel
    {
        public static int Width
        {
            get { return Draw.Measure(Features.ComingLater, Fonts.Small).Width + Dpi.S(16); }
        }

        public static void Paint(Graphics g, Theme t, Color bg, int x, int cy)
        {
            int h = Fonts.Small.Height + Dpi.S(4);
            RectangleF pill = new RectangleF(x + 0.5f, cy - h / 2f, Width - 1f, h);
            Shapes.Fill(g, pill, h / 2f, Theme.Mix(t.Divider, bg, 0.4f));
            Shapes.Stroke(g, pill, h / 2f, t.Divider, 1f);
            Draw.Text(g, Features.ComingLater, Fonts.Small, Rectangle.Round(pill), t.Text2, Draw.Line | TextFormatFlags.HorizontalCenter);
        }
    }
    // Publish when the account key is not kept: sign in to Azure, read the key for this publish, and forget it.
    sealed class OwnPublishDialog : GuideForm
    {
        readonly ISecretStore secrets;
        readonly IUpdateKeyStore keys;
        readonly OwnStorage own;
        readonly FlatButton bPublish;
        public string Message = "";
        public bool Ok;

        public OwnPublishDialog(Theme t, IWeb web, ISecretStore secrets, IUpdateKeyStore keys, bool isDemo) : base("Update the agents: Hosted storage", t, web, isDemo)
        {
            this.secrets = secrets;
            this.keys = keys;
            own = OwnStorage.Load(secrets);
            Size = new Size(Dpi.S(780), Dpi.S(480));
            bPublish = Button("Update the agents", delegate { Publish(); });
            bPublish.Primary = true;
            Add(body);
            Rebuild();
        }

        protected override void Build(List<Control> l)
        {
            l.Add(new SectionTitle("TrackVice " + YourStorageUi.RunningVersion + " for the devices"));
            if (own == null) { l.Add(Row(Glyphs.Info, "Hosted storage is not set up", "Set it up in Settings > Agents and updates first.", null)); return; }
            l.Add(OwnSignInRow(own, "The account key of " + own.Account + " is not kept on this PC. Sign in to read it for this update; it is not kept."));
            l.Add(Row(Glyphs.Save, "Update the agents", Message.Length > 0 ? Message : "Uploads this TrackVice with a signed agent/latest.json to " + Arm.AgentFiles + ". Agents install it within 6 hours.", bPublish));
        }

        void Publish()
        {
            if (busy || own == null || Ok) return;
            if (!OwnSignedIn) { note.Say("Sign in to Azure first.", true); return; }
            string msg = "";
            bool ok = false;
            Work("Putting it there...", delegate
            {
                OwnStorage withKey = OwnWithKey(own);
                ok = YourStorageUi.PublishWith(web, withKey, own, secrets, keys, demo, out msg);
            }, delegate { Message = msg; Ok = ok; if (!ok) note.Say(msg, true); }, null);
        }
    }
}
