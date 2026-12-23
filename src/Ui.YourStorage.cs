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

    // Secrets in the TrackVice settings of this Windows user, encrypted with DPAPI.
    public sealed class PrefsSecrets : ISecretStore
    {
        public string Load(string name) { return Secret.Load(name); }

        public void Save(string name, string value)
        {
            if (value == null) Prefs.Set(name, null);
            else Secret.Save(name, value);
        }
    }

    // A page of a short guide: rows that change as it goes, a line for messages in the footer, and work away from the window.
    abstract partial class GuideForm : PageForm
    {
        protected readonly WizardBody body = new WizardBody();
        protected readonly FooterNote note = new FooterNote();
        protected readonly ManualResetEvent cancel = new ManualResetEvent(false);
        protected readonly IWeb web;
        protected readonly bool demo;
        protected bool busy;
        // The code of a sign-in that is waiting.
        protected DeviceCode pending;
        readonly SignInLinks links;

        // The text of a sign-in button while its sign-in waits: copy the code, or open the browser again.
        protected string PendingLabel
        {
            get { return pending != null && pending.IsBrowser ? "Open the browser again" : "Copy code and open"; }
        }

        void BrowserLinks(WebSignIn s, DeviceCode d)
        {
            if (s == null) links.Hide();
            else links.Show(d, delegate { s.UseCode(); }, delegate { s.UseAnotherAccount(); }, delegate { CopyAdminMessage(s); });
        }

        // Puts the message for the administrator of the tenant on the clipboard, while the sign-in waits for the approval page.
        protected void CopyAdminMessage(WebSignIn s)
        {
            if (s == null) return;
            AdminCopy.Copy(s.Tenant, s.ClientId, s.Scopes);
            note.Say(AdminConsent.Copied, false);
        }

        // Whether the footer keeps Copy message to admin after a sign-in that did not work. A window that has the button
        // beside its Sign in button says no.
        protected virtual bool AdminAfterFailure
        {
            get { return true; }
        }

        // The window to the front when the browser has done: the browser was in front while the person signed in.
        protected void Front()
        {
            if (demo || IsDisposed || !IsHandleCreated) return;
            try
            {
                WindowFront.Bring(this);
            }
            catch (Exception) { }
        }

        protected GuideForm(string title, Theme t, IWeb web, bool isDemo) : base(title, t)
        {
            this.web = web;
            demo = isDemo;
            note.Dock = DockStyle.Fill;
            footer.Controls.Add(note);
            // While a sign-in in the browser waits: sign in with a code instead, or with another account.
            links = new SignInLinks(footer, delegate (string text, EventHandler click) { return SmallButton(text, click); });
            note.BringToFront();
            note.ApplyTheme(t);
            AcceptButton = null;
            FormClosed += delegate { cancel.Set(); };
        }

        protected abstract void Build(List<Control> l);

        protected virtual void Nav() { }

        protected void Rebuild()
        {
            List<Control> l = new List<Control>();
            Build(l);
            body.SetItems(l);
            body.ApplyTheme(theme);
            Relayout();
        }

        protected TextBox Field(int width, bool mono)
        {
            TextBox b = new TextBox();
            b.Width = Dpi.S(width);
            b.Font = mono ? Fonts.Mono : Fonts.Ui;
            b.BorderStyle = BorderStyle.FixedSingle;
            b.BackColor = theme.Field;
            b.ForeColor = theme.Text;
            body.Keep.Add(b);
            return b;
        }

        protected ComboBox Combo(int width, bool list)
        {
            ComboBox c = new ComboBox();
            c.Width = Dpi.S(width);
            c.DropDownStyle = list ? ComboBoxStyle.DropDownList : ComboBoxStyle.DropDown;
            c.FlatStyle = FlatStyle.Flat;
            c.Font = Fonts.Ui;
            c.BackColor = theme.Field;
            c.ForeColor = theme.Text;
            c.MaxDropDownItems = 12;
            body.Keep.Add(c);
            return c;
        }

        protected FlatButton Button(string text, EventHandler click)
        {
            FlatButton b = SmallButton(text, click);
            body.Keep.Add(b);
            return b;
        }

        protected T Kept<T>(T c) where T : Control
        {
            body.Keep.Add(c);
            return c;
        }

        protected static SettingRow Row(string glyph, string title, string desc, Control right)
        {
            return new SettingRow(glyph, title, desc, right);
        }

        // Only a web page is opened: the address of a sign-in comes from the answer of the sign-in service.
        protected static void Open(string url)
        {
            try { if (!LaunchGuard.OpenWeb(url)) Menus.Copy(url); }
            catch (Exception) { Menus.Copy(url); }
        }

        protected FlatButton CopyButton(string what, Func<string> text)
        {
            FlatButton b = SmallButton("Copy", delegate
            {
                note.Say(Menus.Copy(text()) ? "Copied the " + what + "." : "The " + what + " could not be copied.", false);
            });
            b.Glyph = Glyphs.Copy;
            b.AutoWidth();
            b.Width += Dpi.S(8);
            return b;
        }

        // Runs a step away from the window. In the demo it runs at once, so a screenshot shows the result.
        protected void Work(string doing, Action job, Action done, Action failed)
        {
            if (busy) return;
            busy = true;
            note.Say(doing, false);
            Nav();
            if (demo)
            {
                Finish(Try(job), done, failed);
                return;
            }
            Thread th = new Thread(delegate ()
            {
                string err = Try(job);
                try { BeginInvoke((MethodInvoker)delegate { Finish(err, done, failed); }); }
                catch (Exception) { }
            });
            th.IsBackground = true;
            th.Start();
        }

        static string Try(Action job)
        {
            try { job(); return null; }
            catch (OperationCanceledException) { return ""; }
            // A message can carry a link with its token (a web error names the address): shown masked.
            catch (Exception ex) { return LaunchGuard.Hide(ex.Message) ?? ""; }
        }

        // The error text of the last step that failed: empty when it was cancelled, null when it did not fail.
        protected string lastError;

        void Finish(string err, Action done, Action failed)
        {
            busy = false;
            lastError = err;
            if (IsDisposed) return;
            // The page and its buttons are drawn again even when what follows the step throws, so a step that failed
            // in an unexpected way never leaves the buttons as they were while it ran.
            try
            {
                if (err == null)
                {
                    note.Say("", false);
                    if (done != null) done();
                }
                else
                {
                    if (failed != null) failed();
                    if (err.Length > 0) note.Say(err, true);
                }
            }
            catch (Exception ex)
            {
                note.Say(LaunchGuard.Message(ex), true);
            }
            finally
            {
                if (!IsDisposed)
                {
                    try { Rebuild(); }
                    catch (Exception) { }
                    Nav();
                    AfterFinish();
                }
            }
        }

        // Called when a step has ended and the page is rebuilt. A choice made while it ran can be acted on here.
        protected virtual void AfterFinish() { }

        // Posts to the window from a step that is still running.
        protected void Ui(Action a)
        {
            if (demo || !InvokeRequired) { a(); return; }
            try { BeginInvoke((MethodInvoker)delegate { a(); }); }
            catch (Exception) { }
        }

        // A device code sign-in. The code is copied and the page opened; pressing the button again does it again.
        protected void SignIn(WebSignIn s, Action<string> say, Action extra, Action done, Action failed)
        {
            say(s.SignedIn ? "Signed in" + (string.IsNullOrEmpty(s.Account) ? "." : " as " + s.Account + ".") : "Starting the sign-in...");
            Rebuild();
            Work("Signing in...", delegate
            {
                // A sign-in made earlier in this run is used again, with a token for more scopes when they are needed.
                if (!s.SignedIn && !s.Quiet())
                {
                    Action<DeviceCode> show = delegate (DeviceCode c)
                    {
                        Ui(delegate
                        {
                            pending = c;
                            BrowserLinks(s, c);
                            say(SignInText.Code(c, s.ClientId));
                            Rebuild();
                            if (!demo) { if (c.IsBrowser) note.Say("Your browser opened the sign-in page. Sign in there. TrackVice waits.", false); else ShowCode(c); }
                        });
                    };
                    // The demo never opens a browser.
                    s.CodeShown = show;
                    DeviceCode d = demo ? s.Start() : s.Begin();
                    show(d);
                    s.Wait(d, cancel);
                }
                if (extra != null) extra();
            }, delegate
            {
                pending = null;
                BrowserLinks(null, null);
                Front();
                say(string.IsNullOrEmpty(s.Account) ? "Signed in." : "Signed in as " + s.Account + ".");
                if (done != null) done();
            }, delegate
            {
                pending = null;
                BrowserLinks(null, null);
                if (AdminAfterFailure) links.ShowAdmin(delegate { CopyAdminMessage(s); });
                if (failed != null) failed();
            });
        }

        // Copy message to admin alone, for a sign-in that is not a WebSignIn (the Key Vault). Null takes it away.
        protected void AdminOnly(Action copy)
        {
            links.ShowAdmin(copy);
        }

        protected void ShowCode(DeviceCode d)
        {
            if (d.IsBrowser)
            {
                Open(d.VerificationUri);
                note.Say("Your browser opened the sign-in page. Sign in there. TrackVice waits.", false);
                return;
            }
            bool copied = Menus.Copy(d.UserCode);
            Open(d.VerificationUri);
            note.Say(copied ? "The code is copied. Paste it on the page that opened, and sign in." : "Enter the code on the page that opened, and sign in.", false);
        }
    }

    // Hosted storage: kept on this PC, shown in Settings, and offered for publishing when TrackVice is newer.
    public static class YourStorageUi
    {
        static ISecretStore secrets;
        static IWeb web;

        // The demo and screenshots put made-up ones here.
        public static ISecretStore Secrets
        {
            get { return secrets ?? (secrets = new PrefsSecrets()); }
            set { secrets = value; }
        }

        public static IWeb Web
        {
            get { return web ?? (web = new HttpWeb()); }
            set { web = value; }
        }

        public static IUpdateKeyStore Keys = new DpapiKeyStore();
        public static bool Demo;

        public static OwnStorage Load()
        {
            return OwnStorage.Load(Secrets);
        }

        // The demo storage, deleted in Azure since it was saved: Settings > Agents and updates says so.
        public static void UseDemoGone()
        {
            UseDemo();
            DemoWizardWeb w = new DemoWizardWeb();
            w.Fail = "gone";
            Web = w;
        }

        // The last check of the saved storage, so the page says when the account is gone instead of looking healthy.
        static StorageCheck lastCheck;
        static string lastCheckFor = "";
        static DateTime lastCheckUtc = DateTime.MinValue;
        static bool checking;
        public static readonly TimeSpan CheckKept = TimeSpan.FromMinutes(5);

        // The check of o when it is recent, else null; a new one is started away from the window, and then runs done.
        public static StorageCheck Checked(OwnStorage o, Control owner, MethodInvoker done)
        {
            if (o == null) return null;
            DateTime now = DateTime.UtcNow;
            if (lastCheck != null && lastCheckFor == o.Account && now - lastCheckUtc < CheckKept && now >= lastCheckUtc) return lastCheck;
            if (checking) return null;
            checking = true;
            IWeb w = Web;
            List<Customer> customers = new List<Customer>();
            try { customers.AddRange(CustomerUi.Book.All); }
            catch (Exception) { }
            WaitCallback job = delegate
            {
                StorageCheck c = null;
                try { c = StorageReach.Check(o, w, null, customers); }
                catch (Exception) { c = null; }
                MethodInvoker after = delegate
                {
                    checking = false;
                    if (c == null) return;
                    lastCheck = c;
                    lastCheckFor = o.Account;
                    lastCheckUtc = DateTime.UtcNow;
                    if (done != null) done();
                };
                if (Demo || owner == null || !owner.IsHandleCreated) { after(); return; }
                try { owner.BeginInvoke(after); }
                catch (Exception) { checking = false; }
            };
            if (Demo) { job(null); return lastCheck != null && lastCheckFor == o.Account ? lastCheck : null; }
            ThreadPool.QueueUserWorkItem(job);
            return null;
        }

        // Forgets the last check, after the storage was set up again or forgotten.
        public static void ForgetCheck()
        {
            lastCheck = null;
            lastCheckFor = "";
        }

        // Made-up storage for screenshots, with an older version published.
        public static void UseDemo()
        {
            Secrets = DemoSecrets();
            Web = new DemoStorageWeb(true);
            Keys = DemoKeys();
            Demo = true;
        }

        public static MemorySecrets DemoSecrets()
        {
            MemorySecrets s = new MemorySecrets();
            AzureAccount a = new AzureAccount();
            a.Name = "contosotrackvice";
            a.BlobEndpoint = "https://contosotrackvice.blob.core.windows.net/";
            a.Location = "westeurope";
            OwnStorage o = OwnStorage.Make(a, Convert.ToBase64String(Encoding.UTF8.GetBytes("made-up key for the TrackVice demo, not a real one")), "Contoso Production", DateTime.UtcNow);
            o.PublishedVersion = "1.1.2";
            o.Save(s);
            return s;
        }

        public static MemoryKeyStore DemoKeys()
        {
            MemoryKeyStore k = new MemoryKeyStore();
            bool created;
            using (UpdateKeys.LoadOrCreate(k, out created)) { }
            return k;
        }

        public static string RunningVersion
        {
            get { return SemVer.OfFile(Program.Location) ?? Program.Version; }
        }

        public static string Expires(OwnStorage o)
        {
            return o.ExpiresUtc.ToLocalTime().ToString("d MMMM yyyy", CultureInfo.CurrentCulture);
        }

        // Publishes the running TrackVice.exe away from the window. done gets the message and whether it worked.
        public static void PublishRunning(Control owner, Action<string, bool> done)
        {
            OwnStorage own = Load();
            if (own == null) { done("Hosted storage is not set up.", false); return; }
            if (!own.KeyKept)
            {
                // The publish link is not kept with the key, so a sign-in reads the key for this publish.
                Form f = owner.FindForm();
                PageForm pf = f as PageForm;
                string msg = "Nothing was put there.";
                bool ok = false;
                using (OwnPublishDialog d = new OwnPublishDialog(pf != null ? pf.CurrentTheme : Theme.Named(Theme.SavedName()), Web, Secrets, Keys, Demo))
                {
                    d.ShowDialog(f);
                    if (d.Message.Length > 0) { msg = d.Message; ok = d.Ok; }
                }
                done(msg, ok);
                return;
            }
            IWeb w = Web;
            ISecretStore s = Secrets;
            IUpdateKeyStore keys = Keys;
            bool demo = Demo;
            Thread th = new Thread(delegate ()
            {
                string msg;
                bool ok = PublishWith(w, own, own, s, keys, demo, out msg);
                try { owner.BeginInvoke((MethodInvoker)delegate { done(msg, ok); }); }
                catch (Exception) { }
            });
            th.IsBackground = true;
            th.Start();
        }

        // Publishes with own, which has a publish link, and saves the version in kept, which may have no key. Runs away from the window.
        public static bool PublishWith(IWeb w, OwnStorage own, OwnStorage kept, ISecretStore s, IUpdateKeyStore keys, bool demo, out string msg)
        {
            try
            {
                byte[] exe = demo ? Encoding.ASCII.GetBytes("MZ TrackVice demo") : File.ReadAllBytes(Program.Location);
                string v = RunningVersion;
                bool created;
                using (RSACryptoServiceProvider key = UpdateKeys.LoadOrCreate(keys, out created))
                {
                    string problem = OwnPublish.KeyProblem(w, own, UpdateKeys.PublicKey(key));
                    if (problem != null) throw new SetupException(problem);
                    OwnPublish.Publish(w, own, exe, v, key, DateTime.UtcNow);
                }
                kept.PublishedVersion = own.PublishedVersion;
                kept.Save(s);
                msg = "TrackVice " + v + " is there for the devices in Hosted storage." + (created ? " A new update signature was made: customer codes made before have the old one, so make them again." : " Agents install it within 6 hours.");
                return true;
            }
            catch (Exception ex)
            {
                msg = "Nothing was put there: " + StorageReach.Message(ex.Message);
                return false;
            }
        }

        static FlatButton Small(Theme theme, string text, EventHandler click)
        {
            FlatButton b = new FlatButton(text, null);
            b.Compact = true;
            b.AutoWidth();
            b.Width += Dpi.S(8);
            b.Click += Safe.Wrap(click);
            b.ApplyTheme(theme);
            return b;
        }

        // The Hosted storage section of Settings.
        public static List<Control> SettingRows(Theme theme, MethodInvoker relayout)
        {
            List<Control> l = new List<Control>();
            SettingRow main = null, version = null, remove = null, security = null, days = null, keyRow = null, agentLinks = null;
            Collapsible versionBox = null, removeBox = null, securityBox = null, daysBox = null, keyBox = null, agentLinksBox = null;
            FlatButton bAgentLinks = null;
            Segmented sDays = null;
            Toggle gAsk = null;
            bool filling = false;
            FlatButton bSetUp = null, bPublish = null, bRemove = null;
            ButtonStrip strip = null;
            MethodInvoker show = null;
            show = delegate
            {
                OwnStorage o = Load();
                string running = RunningVersion;
                // Not set up and not offered for new setups: the button is greyed out and says Coming later.
                bool later = o == null && !Features.HostedOffered(false);
                bSetUp.Text = later ? Features.ComingLater : o == null ? "Set up" : "Set up again";
                bSetUp.Enabled = !later;
                bSetUp.AutoWidth();
                bSetUp.Width += Dpi.S(8);
                strip.Fit();
                main.Desc = later
                    ? "Not set up. " + Features.HostedLater + " Customers > Set up a customer keeps each customer's data in a storage account in the customer's own Azure."
                    : o == null
                    ? "Not set up. One storage account in your Azure for all customers: TrackVice versions for the devices in " + Arm.AgentFiles + ", and a private container for each customer's uploads. Customers > Set up a customer uses it."
                    : o.Account + (o.Subscription.Length > 0 ? " in " + o.Subscription : "") + ". The links to " + Arm.AgentFiles + " are valid until " + Expires(o) + ". " + (o.KeyKept ? "The account key and the links are kept on this PC, encrypted for your Windows account." : "The read link is kept on this PC, encrypted for your Windows account; the account key is not.");
                StorageCheck sc = o != null ? Checked(o, main, delegate { show(); }) : null;
                bool gone = sc != null && sc.Gone;
                if (gone) main.Desc = sc.Headline + " " + sc.Why + (sc.Confirmed ? " Set up again forgets it on this PC, then finds or makes a storage account. " : " TrackVice keeps it until Azure says it is gone: Customers > Set up a customer signs in and asks. ") + sc.CustomersLine;
                bSetUp.Primary = gone;
                versionBox.Shown = removeBox.Shown = securityBox.Shown = daysBox.Shown = keyBox.Shown = agentLinksBox.Shown = o != null;
                if (o != null)
                {
                    filling = true;
                    int di = Array.IndexOf(StorageSecurity.DayChoices, o.RetentionDays);
                    sDays.Selected = di >= 0 ? di : Array.IndexOf(StorageSecurity.DayChoices, StorageSecurity.DefaultDays);
                    gAsk.On = o.AskKey;
                    filling = false;
                    security.Desc = "Reads " + o.Account + " through Azure: anonymous blob access, HTTPS only, minimum TLS 1.2, soft delete of blobs and containers, and the rule that deletes old uploads. A setting that is not in order can be changed, one at a time, after you confirm. The account may also be used for other things, so TrackVice never changes network rules or keys.";
                    days.Desc = "The lifecycle rule " + StorageSecurity.RuleName + " deletes blobs in the containers tv-... this many days after they last changed. "
                        + (o.RuleDays == o.RetentionDays ? "The rule in Azure does this." : o.RuleDays > 0 ? "The rule in Azure deletes after " + o.RuleDays + " days; Check security updates it." : "TrackVice has not seen the rule in Azure; Check security adds it.");
                    keyRow.Desc = o.KeyKept
                        ? "Off: the account key is kept on this PC, encrypted for your Windows account, so Set up a customer needs no Azure sign-in. On: the key and the write link of the agent files are deleted from this PC, and Set up a customer, Update the agents, Make new links and Remove customer sign in to Azure to read the key, and forget it after."
                        : "On: the account key is not kept on this PC. Set up a customer, Update the agents, Make new links and Remove customer sign in to Azure to read it, and forget it after." + (o.AskKey ? "" : " It is kept again the next time it is read.");
                    bool need = OwnPublish.Needed(o, o.PublishedVersion, running);
                    version.Desc = (o.PublishedVersion.Length > 0 ? "There now: " + o.PublishedVersion + "." : "Nothing is there for the devices yet.") + " This is TrackVice " + running + "."
                        + (need ? " Update the agents uploads it with a signed agent/latest.json, and the agents install it within 6 hours." : "");
                    bPublish.Enabled = need && !gone;
                    agentLinks.Desc = (o.AgentLinksRevocable ? "The read and write links of " + Arm.AgentFiles + " are signed with access policies, so they can be stopped." : "The read and write links of " + Arm.AgentFiles + " were made without an access policy: they work until they expire and cannot be stopped.")
                        + " Make new agent links makes links that can be stopped and stops the ones signed with a policy before. Devices then need the new customer code to find updates." + (o.KeyKept ? "" : " Needs the account key on this PC: turn off the sign-in setting above first.");
                    bAgentLinks.Enabled = o.KeyKept;
                }
                main.Invalidate();
                version.Invalidate();
                security.Invalidate();
                days.Invalidate();
                keyRow.Invalidate();
                relayout();
            };
            bSetUp = Small(theme, "Set up", delegate
            {
                Form f = bSetUp.FindForm();
                OwnStorage had = Load();
                if (had == null && !Features.HostedOffered(false)) return;
                StorageCheck sc = had != null && lastCheck != null && lastCheckFor == had.Account ? lastCheck : null;
                if (sc != null && sc.Confirmed)
                {
                    if (!Demo && MessageBox.Show(f, SetupWizardRun.ForgetText(had, sc) + "\n\nForget it and set up storage again?", "Set up storage again", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                    OwnStorage.Forget(Secrets);
                    ForgetCheck();
                }
                else if (sc != null && sc.Gone && !Demo)
                {
                    // DNS alone is not enough to forget a storage account: it can be a filter or a wrong answer.
                    MessageBox.Show(f, "DNS cannot find " + sc.Host + ", but Azure has not said the account is gone, so TrackVice keeps it. Customers > Set up a customer signs in to Azure and asks. If you know it was deleted, press Remove first.", "Set up storage again", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                // The theme may have been changed in Settings since these rows were made.
                PageForm page = f as PageForm;
                using (YourStorageDialog d = YourStorageDialog.ForLive(page != null ? page.CurrentTheme : theme, had != null)) d.ShowDialog(f);
                show();
            });
            bPublish = Small(theme, "Update the agents", delegate
            {
                bPublish.Enabled = false;
                version.Desc = "Putting it there...";
                version.Invalidate();
                PublishRunning(bPublish, delegate (string msg, bool ok) { show(); version.Desc = msg; version.Invalidate(); relayout(); });
            });
            bPublish.Primary = true;
            bRemove = Small(theme, "Remove", delegate
            {
                if (MessageBox.Show(bRemove.FindForm(), "Forget Hosted storage on this PC? The account key and the links are deleted here. Nothing in Azure is deleted, and devices keep working.", "Hosted storage", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
                OwnStorage.Forget(Secrets);
                ForgetCheck();
                show();
            });
            bAgentLinks = Small(theme, "Make new agent links", delegate
            {
                OwnStorage o = Load();
                if (o == null || !o.KeyKept) return;
                if (Demo)
                {
                    agentLinks.Desc = "In the demo nothing is changed. " + AgentLinksRenewal.Explain;
                    agentLinks.Invalidate();
                    relayout();
                    return;
                }
                if (MessageBox.Show(bAgentLinks.FindForm(), AgentLinksRenewal.Explain + "\n\nMake new agent links?", "Make new agent links", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
                List<string> names = new List<string>();
                foreach (Customer c in CustomerUi.Book.All) names.Add(c.Name);
                string msg;
                try
                {
                    AgentLinksRenewal r = AgentLinksRenewal.Make(Web, o, Secrets, names, DateTime.UtcNow);
                    // Check my setup names these customers until their script is in Intune again.
                    StaleScriptsUi.Add(r.Changed);
                    msg = "The new agent links are signed with " + r.Links.ReadPolicy + " and " + r.Links.WritePolicy + ". They work within 30 seconds."
                        + (r.OldWithoutPolicy ? " The old links had no policy, so they keep working until they expire." : " The old ones stop.")
                        + (r.Changed.Count > 0 ? " Update the script in Intune for: " + string.Join(", ", r.Changed.ToArray()) + "." : "") + " " + r.VaultText();
                }
                catch (Exception ex) { msg = "No new agent links: " + ex.Message; }
                show();
                agentLinks.Desc = msg;
                agentLinks.Invalidate();
                relayout();
            });
            FlatButton bCheck = Small(theme, "Check security", delegate
            {
                Form f = bSetUp.FindForm();
                PageForm page = f as PageForm;
                using (StorageSecurityDialog d = StorageSecurityDialog.ForLive(page != null ? page.CurrentTheme : theme)) d.ShowDialog(f);
                show();
            });
            string[] dayNames = new string[StorageSecurity.DayChoices.Length];
            for (int i = 0; i < dayNames.Length; i++) dayNames[i] = StorageSecurity.DayChoices[i].ToString(CultureInfo.InvariantCulture) + " days";
            sDays = new Segmented(dayNames);
            sDays.Changed += Safe.Wrap(delegate
            {
                if (filling) return;
                OwnStorage o = Load();
                if (o == null) return;
                o.RetentionDays = StorageSecurity.DayChoices[sDays.Selected];
                o.Save(Secrets);
                show();
            });
            gAsk = new Toggle();
            gAsk.Changed += Safe.Wrap(delegate
            {
                if (filling) return;
                OwnStorage o = Load();
                if (o == null) return;
                if (gAsk.On && o.KeyKept && !Demo && MessageBox.Show(gAsk.FindForm(), "Delete the account key of " + o.Account + " and the write link of the agent files from this PC? Set up a customer, Update the agents, Make new links and Remove customer then sign in to Azure to read the key. Nothing in Azure is changed.", "Hosted storage", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
                {
                    filling = true;
                    gAsk.On = false;
                    filling = false;
                    return;
                }
                o.AskKey = gAsk.On;
                if (o.AskKey) o.DropKey();
                o.Save(Secrets);
                show();
            });
            strip = new ButtonStrip(bSetUp);
            main = new SettingRow(Glyphs2.Folder, "Hosted storage", "", strip);
            version = new SettingRow(Glyphs2.Sync, "TrackVice for the devices", "", new ButtonStrip(PublishExplainDialog.Button(theme), bPublish));
            remove = new SettingRow(Glyphs.Shield, "Remove", "Forgets the account key and the links on this PC. Nothing in Azure is deleted.", bRemove);
            security = new SettingRow(Glyphs.Shield, "Security", "", bCheck);
            days = new SettingRow(Glyphs2.Calendar, "Delete uploads after", "", sDays);
            agentLinks = new SettingRow(Glyphs2.Sync, "Agent links", "", bAgentLinks);
            agentLinksBox = new Collapsible(agentLinks);
            keyRow = new SettingRow(Glyphs.Shield, "Ask for Azure sign-in when adding a customer instead of keeping the account key on this PC", "", gAsk);
            securityBox = new Collapsible(security);
            daysBox = new Collapsible(days);
            keyBox = new Collapsible(keyRow);
            l.Add(new SectionTitle("Hosted storage"));
            versionBox = new Collapsible(version);
            removeBox = new Collapsible(remove);
            l.Add(main);
            l.Add(versionBox);
            l.Add(securityBox);
            l.Add(daysBox);
            l.Add(keyBox);
            l.Add(agentLinksBox);
            l.Add(removeBox);
            show();
            return l;
        }
    }

    // A setting row that takes no room in a page while it is not shown. The page lays out every item, hidden or not.
    sealed class Collapsible : Panel, IThemed, IMeasured
    {
        readonly SettingRow row;
        bool shown = true;

        public Collapsible(SettingRow row)
        {
            this.row = row;
            row.Dock = DockStyle.Fill;
            Controls.Add(row);
        }

        public bool Shown
        {
            get { return shown; }
            set { shown = value; row.Visible = value; }
        }

        public int Measure(int width)
        {
            return shown ? row.Measure(width) : 0;
        }

        public void ApplyTheme(Theme t)
        {
            BackColor = t.Bg;
            row.ApplyTheme(t);
        }
    }

    // In the status bar: the running version is newer than the one in Hosted storage. Publishes only when clicked.
    public sealed class PublishNote : FlatControl
    {
        const string Action = "Update the agents";
        public event EventHandler PublishClicked;
        bool working;

        public PublishNote()
        {
            Cursor = Cursors.Hand;
            TabStop = false;
        }

        public void Say(string text, bool action)
        {
            Text = text;
            working = !action;
            Cursor = action ? Cursors.Hand : Cursors.Default;
            Fit();
            Invalidate();
        }

        void Fit()
        {
            int w = TextRenderer.MeasureText(Text, Fonts.Ui).Width + Dpi.S(8);
            if (!working) w += TextRenderer.MeasureText(Action, Fonts.UiSemibold).Width + Dpi.S(4);
            Width = w + Dpi.S(20);
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (!working && PublishClicked != null) PublishClicked(this, e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Bg);
            int tw = TextRenderer.MeasureText(Text, Fonts.Ui).Width;
            int x = Dpi.S(16);
            Draw.Text(g, Text, Fonts.Ui, new Rectangle(x, 0, tw + 2, Height), T.Text2, Draw.Line);
            if (working) return;
            Font f = hover ? new Font(Fonts.UiSemibold, FontStyle.Underline) : Fonts.UiSemibold;
            try { Draw.Text(g, Action, f, new Rectangle(x + tw + Dpi.S(8), 0, Width - x - tw - Dpi.S(8), Height), T.Accent, Draw.Line); }
            finally { if (hover) f.Dispose(); }
        }
    }

    // Sets up Hosted storage once: sign in to Azure, pick or make the account, and Set up.
    sealed class YourStorageDialog : GuideForm
    {
        readonly ISecretStore secrets;
        readonly IUpdateKeyStore keys;
        readonly Func<byte[]> exe;
        readonly string version;
        readonly OwnStorageRun run = new OwnStorageRun();
        readonly TextBox tTenant, tAccount;
        readonly ComboBox cSub, cGroup, cRegion, cAccount;
        readonly Segmented sKind;
        readonly FlatButton bArm, bSetUp;
        WebSignIn armIn;
        string armText = "";
        List<AzureSubscription> subs = new List<AzureSubscription>();
        List<AzureAccount> accounts = new List<AzureAccount>();
        bool filling;
        readonly List<UsedAccount> used;
        readonly Toggle gAsk;
        readonly Segmented sDays;
        // The account the customers' links point at, to select once the subscription is read.
        string preselect;
        // What is ticked in the What you need box.
        readonly HashSet<string> ticks = new HashSet<string>();

        // Hosted storage is not set up on this PC and not offered for new setups: the window says it is coming later.
        readonly bool later;

        public YourStorageDialog(Theme t, IWeb web, ISecretStore secrets, IUpdateKeyStore keys, Func<byte[]> exe, string version, bool isDemo, IEnumerable<Customer> customers)
            : this(t, web, secrets, keys, exe, version, isDemo, customers, false)
        {
        }

        // again: Set up storage again, after the account was deleted in Azure and forgotten on this PC.
        public YourStorageDialog(Theme t, IWeb web, ISecretStore secrets, IUpdateKeyStore keys, Func<byte[]> exe, string version, bool isDemo, IEnumerable<Customer> customers, bool again) : base("Hosted storage", t, web, isDemo)
        {
            used = StorageFinder.Used(customers ?? new List<Customer>());
            OwnStorage before = OwnStorage.Load(secrets);
            later = !isDemo && !again && !Features.HostedOffered(before != null);
            gAsk = Kept(new Toggle());
            gAsk.On = before != null && before.AskKey;
            string[] dayNames = new string[StorageSecurity.DayChoices.Length];
            for (int i = 0; i < dayNames.Length; i++) dayNames[i] = StorageSecurity.DayChoices[i].ToString(CultureInfo.InvariantCulture) + " days";
            sDays = Kept(new Segmented(dayNames));
            int di = Array.IndexOf(StorageSecurity.DayChoices, before != null ? before.RetentionDays : StorageSecurity.DefaultDays);
            sDays.Selected = di >= 0 ? di : Array.IndexOf(StorageSecurity.DayChoices, StorageSecurity.DefaultDays);
            this.secrets = secrets;
            this.keys = keys;
            this.exe = exe;
            this.version = version;
            Size = new Size(Dpi.S(860), Dpi.S(760));
            tTenant = Field(300, false);
            tAccount = Field(220, true);
            tAccount.MaxLength = 24;
            tAccount.CharacterCasing = CharacterCasing.Lower;
            if (demo) tAccount.Text = "contosotrackvice";
            cSub = Combo(360, true);
            cGroup = Combo(260, false);
            cGroup.Text = "rg-trackvice";
            cRegion = Combo(200, false);
            foreach (string r in Arm.Regions) cRegion.Items.Add(r);
            cRegion.Text = Arm.DefaultRegion;
            cAccount = Combo(360, true);
            sKind = Kept(new Segmented("New account", "Existing account"));
            bArm = Button("Sign in", delegate { SignInAzure(); });
            bSetUp = Button("Set up", delegate { SetUp(); });
            bSetUp.Primary = true;
            cSub.SelectedIndexChanged += delegate { if (!filling) { chosenSub = cSub.SelectedItem as AzureSubscription; LoadSubscription(); } };
            watch.Interval = 400;
            watch.Tick += delegate { WatchSubscription(); };
            watch.Start();
            FormClosed += delegate { watch.Stop(); watch.Dispose(); };
            cSub.SelectionChangeCommitted += delegate { chosenSub = cSub.SelectedItem as AzureSubscription; LoadSubscription(); };
            sKind.Changed += delegate { run.NewAccount = sKind.Selected == 0; Rebuild(); };
            foreach (Control c in new Control[] { cGroup, cRegion, tAccount }) c.TextChanged += delegate { if (!filling) Plan(); };
            cAccount.SelectedIndexChanged += delegate { if (!filling) { Plan(); Rebuild(); } };
            sDays.Changed += delegate { Plan(); };
            gAsk.Changed += delegate { Plan(); };
            Add(body);
            Rebuild();
        }

        public static YourStorageDialog ForLive(Theme t)
        {
            return ForLive(t, false);
        }

        public static YourStorageDialog ForLive(Theme t, bool again)
        {
            YourStorageDialog d = new YourStorageDialog(t, YourStorageUi.Web, YourStorageUi.Secrets, YourStorageUi.Keys, delegate { return File.ReadAllBytes(Program.Location); }, YourStorageUi.RunningVersion, false, CustomerUi.Book.All, again);
            d.Shown += delegate { if (!d.later && SignIns.Has(d.web, Arm.ClientId, d.tTenant.Text, Arm.Scope)) d.SignInAzure(); };
            return d;
        }

        // tab 0: before the sign-in, 1: signed in, 2: set up.
        public static YourStorageDialog ForDemo(Theme t, int tab)
        {
            MemoryKeyStore k = new MemoryKeyStore();
            YourStorageDialog d = new YourStorageDialog(t, new DemoStorageWeb(true), new MemorySecrets(), k, delegate { return Encoding.ASCII.GetBytes("MZ TrackVice demo"); }, YourStorageUi.RunningVersion, true, DemoStorageWeb.Customers());
            if (tab >= 1) d.SignInAzure();
            if (tab >= 2 && tab < 4) d.SetUp();
            d.note.Say("", false);
            // tab 4: a long message in the footer, as when a role is missing.
            if (tab == 4) d.note.Say("Your account may not create the resource group rg-contoso. It needs the Azure role Contributor (or Owner) on the subscription. An Owner of the subscription can give it: in the Azure portal, open the subscription, then Access control (IAM) and Add role assignment. A role given a minute ago can take a few minutes to work.", true);
            return d;
        }

        public bool IsSetUp
        {
            get { return run.Result != null; }
        }

        protected override void Build(List<Control> l)
        {
            l.Add(new SectionTitle("Hosted storage"));
            if (later && run.Result == null)
            {
                l.Add(Row(Glyphs.Info, Features.ComingLater, Features.HostedLater + " Customers > Set up a customer keeps each customer's data in a storage account in the customer's own Azure.", null));
                return;
            }
            l.Add(Row(Glyphs.Info, "What this does", "Sets up one storage account in your Azure for all customers. TrackVice versions go in the container " + Arm.AgentFiles + ", where devices download them, and Set up a customer makes a private container for each customer's uploads. The account key is kept on this PC, encrypted for your Windows account, to make those containers and their links, unless you choose below to sign in each time. Signing in and listing change nothing.", null));
            if (run.Result == null)
            {
                NeedsBox needs = new NeedsBox("What you need", SetupNeeds.BoxIntro, SetupNeeds.StorageChecklist(), ticks, "Roles and consent as a table");
                needs.MoreClicked += delegate { Open(AddCustomerUi.AgentDoc + "#what-you-need"); };
                l.Add(needs);
            }
            if (run.Result != null)
            {
                l.Add(new SectionTitle("Done"));
                l.Add(Row(Glyphs.Save, "Made", string.Join("\n", run.Done.ToArray()), null));
                l.Add(Row(Glyphs2.Help, "Next", "Add your customers with Customers > Set up a customer. When you update TrackVice, it offers Update the agents, which puts the new version in Hosted storage.", null));
                AddSecurityRows(l, run.Result, ArmApi, secrets);
                return;
            }
            l.Add(new SectionTitle("Sign in"));
            l.Add(Row(Glyphs.Shield, "Azure tenant", "Where your subscription is. Empty signs in to the tenant of your account.", tTenant));
            bArm.Text = armIn != null && armIn.SignedIn ? "Sign in again" : pending != null ? PendingLabel : "Sign in";
            l.Add(Row(Glyphs2.Sync, "Sign in to Azure", armText.Length > 0 ? armText : "In your browser. Reads your subscriptions; nothing is changed.", bArm));
            if (armIn == null || !armIn.SignedIn || subs.Count == 0) return;
            l.Add(new SectionTitle("Storage account"));
            AzureSubscription sub = ShownSubscription();
            l.Add(Row(Glyphs2.Settings, "Subscription", sub != null ? "ID " + sub.Id : "", cSub));
            l.Add(Row(Glyphs2.Folder, "Account", "A new account just for TrackVice, or an existing one that gets the container " + Arm.AgentFiles + ".", sKind));
            if (run.NewAccount)
            {
                l.Add(Row(Glyphs2.Folder, "Resource group", "Pick one, or type a name to make a new group.", cGroup));
                l.Add(Row(Glyphs2.Apps, "Name", "3 to 24 lowercase letters and digits, unique in all of Azure. Checked with Azure before it is made.", tAccount));
                l.Add(Row(Glyphs.Info, "Region", "Where the data of your customers is kept.", cRegion));
            }
            else l.Add(Row(Glyphs2.Folder, "Existing account", accounts.Count == 0 ? "This subscription has no storage accounts." + (diag.Length > 0 ? " " + diag : "") : (UsedText() + " Its settings are kept. Account key access must be on.").Trim(), cAccount));
            l.Add(Row(Glyphs2.Calendar, "Delete uploads after", "The lifecycle rule " + StorageSecurity.RuleName + " deletes blobs in the containers tv-... this many days after they last changed. Other rules on the account are kept.", sDays));
            l.Add(Row(Glyphs.Shield, "Ask for Azure sign-in when adding a customer instead of keeping the account key on this PC", "Off: the account key is kept on this PC, encrypted for your Windows account. On: it is not kept, and Set up a customer and Update the agents sign in to Azure to read it.", gAsk));
            l.Add(Row(Glyphs.Save, "Set up", PlanText(), bSetUp));
        }

        // "Used by your customers ..." for the account picked, or empty.
        string UsedText()
        {
            AzureAccount a = cAccount.SelectedItem as AzureAccount;
            if (a == null) return "";
            foreach (UsedAccount u in used) if (string.Equals(u.Name, a.Name, StringComparison.OrdinalIgnoreCase)) return StorageFinder.UsedLine(u.Customers);
            return "";
        }

        string GroupName
        {
            get { return (cGroup.Text ?? "").Trim(); }
        }

        string RegionName
        {
            get { return (cRegion.Text ?? "").Trim().ToLowerInvariant().Replace(" ", ""); }
        }

        bool GroupExists(string name)
        {
            foreach (object o in cGroup.Items) if (string.Equals(o as string, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        string PlanText()
        {
            StringBuilder b = new StringBuilder("Makes ");
            if (run.NewAccount)
            {
                if (GroupName.Length > 0 && !GroupExists(GroupName)) b.Append("the resource group ").Append(GroupName).Append(" in ").Append(RegionName).Append(", ");
                b.Append("the storage account ").Append(tAccount.Text.Trim()).Append(" (StorageV2, Standard_LRS, ").Append(RegionName).Append(", HTTPS only, TLS 1.2 or later, no anonymous access), and in it ");
            }
            else
            {
                AzureAccount a = cAccount.SelectedItem as AzureAccount;
                b.Append("in ").Append(a != null ? a.Name : "the account").Append(" ");
            }
            b.Append("the private container ").Append(Arm.AgentFiles).Append(", and the lifecycle rule ").Append(StorageSecurity.RuleName).Append(" that deletes uploads after ").Append(StorageSecurity.DayChoices[sDays.Selected]).Append(" days. ");
            if (gAsk.On) b.Append("Reads the account key once and keeps only a read link to ").Append(Arm.AgentFiles).Append(" on this PC");
            else b.Append("Reads the account key once and keeps it on this PC with a read link and a write link to ").Append(Arm.AgentFiles);
            b.Append(", valid for 5 years. Makes the update signature if this PC has none, puts this TrackVice ").Append(version).Append(" there for the devices if nothing is there yet, and checks the security of the account.");
            return b.ToString();
        }

        void Plan()
        {
            foreach (Control c in body.Controls)
            {
                SettingRow r = c as SettingRow;
                if (r != null && r.Accessory == bSetUp) { r.Desc = PlanText(); r.Invalidate(); }
            }
            Relayout();
        }

        Arm ArmApi()
        {
            Arm a = new Arm(web, armIn.Token);
            if (demo) a.Pause = delegate { };
            return a;
        }

        void SignInAzure()
        {
            if (busy && pending != null) { ShowCode(pending); return; }
            if (busy) return;
            WebSignIn s = SignIns.Get(web, Arm.ClientId, tTenant.Text, Arm.Scope);
            armIn = s;
            subs = new List<AzureSubscription>();
            List<AzureSubscription> got = null;
            List<FoundAccount> found = null;
            SignIn(s, delegate (string text) { armText = text; }, delegate
            {
                Arm a = new Arm(web, s.Token);
                got = a.Subscriptions();
                Ui(delegate { note.Say("Looking for the storage account your customers use...", false); });
                found = StorageFinder.Find(a, got, used);
            }, delegate
            {
                subs = got ?? new List<AzureSubscription>();
                if (subs.Count == 0) armText += " The account has no enabled subscriptions in this tenant. Check the Azure tenant.";
                int pick = 0;
                preselect = null;
                if (found != null && found.Count > 0)
                {
                    FoundAccount f = found[0];
                    for (int i = 0; i < subs.Count; i++) if (subs[i].Id == f.Subscription.Id) pick = i;
                    preselect = f.Account.Name;
                    armText += " Found " + f.Account.Name + ", which your customers use.";
                }
                filling = true;
                cSub.Items.Clear();
                foreach (AzureSubscription x in subs) cSub.Items.Add(x);
                filling = false;
                chosenSub = subs.Count > 0 ? subs[pick] : null;
                if (subs.Count > 0) cSub.SelectedIndex = pick;
            }, delegate { armText = ""; armIn = null; });
        }

        AzureSubscription chosenSub;
        readonly System.Windows.Forms.Timer watch = new System.Windows.Forms.Timer();
        string loadedSub = "";

        // Does not depend on the box raising its events: what the box shows is read when the window is free.
        void WatchSubscription()
        {
            if (busy || armIn == null || !armIn.SignedIn || subs.Count == 0) return;
            AzureSubscription s = cSub.SelectedItem as AzureSubscription;
            if (s == null || s.Id == loadedSub) return;
            chosenSub = s;
            LoadSubscription();
        }
        string diag = "";
        bool reloadSub;

        protected override void AfterFinish()
        {
            SyncSubscriptionBox();
            if (!reloadSub) return;
            reloadSub = false;
            LoadSubscription();
        }

        // The subscription the box shows: its text is what the person sees, so that decides.
        AzureSubscription ShownSubscription()
        {
            if (chosenSub != null) return chosenSub;
            return cSub.SelectedItem as AzureSubscription;
        }

        // The box must show the subscription that is read.
        void SyncSubscriptionBox()
        {
            if (chosenSub == null || cSub.SelectedItem == chosenSub) return;
            bool was = filling;
            filling = true;
            cSub.SelectedItem = chosenSub;
            filling = was;
        }

        void LoadSubscription()
        {
            AzureSubscription s = ShownSubscription();
            if (s == null || armIn == null || !armIn.SignedIn) return;
            // Another step is running: the subscription is read when it has ended, so the choice is not lost.
            if (busy) { reloadSub = true; return; }
            run.Subscription = s;
            loadedSub = s.Id;
            // An error about the subscription chosen before no longer applies.
            note.Say("", false);
            List<KeyValuePair<string, string>> groups = null;
            List<AzureAccount> accts = null;
            Work("Reading " + s.Name + "...", delegate
            {
                Arm a = ArmApi();
                groups = a.ResourceGroups(s.Id);
                accts = a.StorageAccounts(s.Id);
            }, delegate
            {
                diag = "Azure answered for " + s.Name + " (" + s.Id + "): " + groups.Count + " resource groups and " + accts.Count + " storage accounts, signed in as " + (string.IsNullOrEmpty(armIn.Account) ? "an unknown account" : armIn.Account) + ".";
                filling = true;
                string keep = cGroup.Text;
                cGroup.Items.Clear();
                foreach (KeyValuePair<string, string> g in groups) cGroup.Items.Add(g.Key);
                cGroup.Text = keep;
                accounts = accts;
                cAccount.Items.Clear();
                foreach (AzureAccount x in accts) cAccount.Items.Add(x);
                if (accts.Count > 0) cAccount.SelectedIndex = 0;
                bool pre = false;
                if (preselect != null)
                    for (int i = 0; i < accts.Count; i++)
                        if (string.Equals(accts[i].Name, preselect, StringComparison.OrdinalIgnoreCase)) { cAccount.SelectedIndex = i; pre = true; }
                preselect = null;
                filling = false;
                if (pre) sKind.Selected = 1;
            }, null);
        }

        void SetUp()
        {
            if (busy || run.Subscription == null) return;
            // What the box shows is what is used, never an older choice.
            AzureSubscription shown = ShownSubscription();
            if (shown != null) run.Subscription = shown;
            run.NewAccount = sKind.Selected == 0;
            if (run.NewAccount)
            {
                string rule = Arm.NameRule(tAccount.Text.Trim());
                if (rule != null) { note.Say(rule, true); return; }
                if (GroupName.Length == 0) { note.Say("Pick or enter a resource group.", true); return; }
                if (run.Account == null)
                {
                    run.AccountName = tAccount.Text.Trim();
                    run.ResourceGroup = GroupName;
                    run.NewGroup = !GroupExists(GroupName);
                    run.Region = RegionName.Length > 0 ? RegionName : Arm.DefaultRegion;
                }
            }
            else
            {
                if (!(cAccount.SelectedItem is AzureAccount)) { note.Say("Pick a storage account.", true); return; }
                run.Account = (AzureAccount)cAccount.SelectedItem;
            }
            if (!demo && MessageBox.Show(this, PlanText() + "\n\nSet this up in " + run.Subscription.Name + " (" + run.Subscription.Id + ")?", "Hosted storage", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            run.AskKey = gAsk.On;
            run.RetentionDays = StorageSecurity.DayChoices[sDays.Selected];
            byte[] file;
            try { file = exe(); }
            catch (Exception ex) { note.Say("TrackVice.exe could not be read: " + ex.Message, true); return; }
            Arm arm = ArmApi();
            Work("Setting up...", delegate
            {
                run.Run(arm, web, keys, secrets, file, version, DateTime.UtcNow, delegate (string p) { Ui(delegate { note.Say(p, false); }); });
                Ui(delegate { note.Say("Checking the security of " + run.Account.Name + "...", false); });
                try
                {
                    ReadSecurity(arm, run.Result, run.Account);
                    run.Result.Save(secrets);
                }
                catch (SetupException ex) { run.Done.Add("The security check could not read the account: " + ex.Message); }
            }, delegate
            {
                bClose.Text = "Close";
                bClose.Primary = true;
                bClose.Invalidate();
            }, null);
        }
    }
}
