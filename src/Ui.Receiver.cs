namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.IO;
    using System.Text;
    using System.Windows.Forms;

    // A new customer whose devices upload to a web server of the customer's own. Three parts: the links and the nginx
    // configuration, a check of the server, and the platform script in Intune with the customer saved.
    sealed class ReceiverDialog : GuideForm
    {
        readonly CustomerBook book;
        readonly ISecretStore secrets;
        readonly IUpdateKeyStore keys;
        readonly IReceiverHttp http;
        readonly ReceiverCustomerRun run = new ReceiverCustomerRun();
        readonly TextBox tName, tServer, tFolder, tRoot;
        readonly FlatButton bMake, bCopy, bSave, bDocker, bQuota, bCheck, bGraph, bAdd, bScriptCopy, bScriptSave;
        WebSignIn graphIn;
        List<ReceiverCheckLine> checks;
        string makeText = "", graphText = "", addText = "";
        bool added;

        public ReceiverDialog(Theme t, CustomerBook book, IWeb web, ISecretStore secrets, IUpdateKeyStore keys, IReceiverHttp http, bool isDemo) : base("Your own web server", t, web, isDemo)
        {
            this.book = book;
            this.secrets = secrets;
            this.keys = keys;
            this.http = http;
            Size = new Size(Dpi.S(820), Dpi.S(700));
            tName = Field(260, false);
            tServer = Field(260, false);
            tFolder = Field(200, true);
            tRoot = Field(200, true);
            tRoot.Text = run.Root;
            tName.Leave += delegate { if (tFolder.Text.Trim().Length == 0 && tName.Text.Trim().Length > 0) tFolder.Text = ReceiverCustomerRun.FolderFor(tName.Text); };
            bMake = Button("Make", delegate { Make(); });
            bMake.Primary = true;
            bCopy = Button("Copy", delegate { note.Say(Menus.Copy(run.Nginx, true) ? "Copied the configuration. It holds both tokens." : "The configuration could not be copied.", false); });
            bSave = Button("Save…", delegate { SaveConfig(); });
            bDocker = Button("Save for Docker\u2026", delegate { SaveDocker(); });
            bQuota = Button("Copy", delegate { note.Say(Menus.Copy(ReceiverLinks.QuotaCommands(run.Root, ReceiverLinks.DefaultQuotaGb)) ? "Copied the commands." : "The commands could not be copied.", false); });
            bCheck = Button("Check", delegate { Check(); });
            bGraph = Button("Sign in", delegate { SignInIntune(); });
            bAdd = Button("Set up a customer", delegate { AddCustomer(); });
            bAdd.Primary = true;
            bScriptCopy = Button("Copy", delegate { note.Say(Menus.Copy(run.Run.Script, true) ? "Copied the script. It holds the customer code." : "The script could not be copied.", false); });
            bScriptSave = Button("Save the script (holds the code)\u2026", delegate { SaveScript(); });
            Add(body);
            Rebuild();
        }

        public static void Open(IWin32Window owner, Theme t)
        {
            if (YourStorageUi.Load() == null)
            {
                MessageBox.Show(owner, "Set up Hosted storage first. Devices download TrackVice and its updates from it, also when their sessions go to a web server of the customer.", "Your own web server", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using (ReceiverDialog d = new ReceiverDialog(t, CustomerUi.Book, YourStorageUi.Web, YourStorageUi.Secrets, YourStorageUi.Keys, new ReceiverWeb(), false)) d.ShowDialog(owner);
        }

        // Made-up customer and server, for screenshots. select: "made" after Make, "checked" after the check, "done" at the end.
        public static ReceiverDialog ForDemo(Theme t, string select)
        {
            DemoReceiver srv = new DemoReceiver();
            ReceiverDialog d = new ReceiverDialog(t, CustomerBook.Demo(), new DemoAddCustomerWeb(), YourStorageUi.DemoSecrets(), YourStorageUi.DemoKeys(), srv, true);
            d.tName.Text = "Northwind Traders";
            d.tServer.Text = "trackvice.northwind.example";
            d.tFolder.Text = ReceiverCustomerRun.FolderFor(d.tName.Text);
            if (select == null || select == "start") return d;
            d.Make();
            srv.UploadToken = d.run.Links.UploadToken;
            srv.ViewerToken = d.run.Links.ViewerToken;
            if (select == "checked" || select == "done") d.Check();
            if (select == "done") { d.SignInIntune(); d.AddCustomer(); }
            int y = select == "made" ? 380 : 5000;
            d.Shown += delegate { d.BeginInvoke((MethodInvoker)delegate { foreach (Control c in d.Controls) { Panel p = c as Panel; if (p != null && p.AutoScroll) p.AutoScrollPosition = new Point(0, Dpi.S(y)); } }); };
            return d;
        }

        bool IntuneReady
        {
            get { return graphIn != null && graphIn.SignedIn; }
        }

        protected override void Build(List<Control> l)
        {
            Destination what = DeviceDestinations.Find(DeviceDestinations.Receiver);
            l.Add(new SectionTitle("Your own web server"));
            l.Add(Row(Glyphs.Info, "What it does", what.Summary + " TrackVice and its updates still come from Hosted storage.", null));
            l.Add(Row(Glyphs.Shield, "On the devices", what.SecretOnDevice + " The viewer link, which can read, stays on this PC.", null));
            bool locked = run.Links != null;
            tName.Enabled = tServer.Enabled = tFolder.Enabled = tRoot.Enabled = !locked && !added;
            l.Add(Row(Glyphs2.Device, "Customer", "The name TrackVice shows.", tName));
            l.Add(Row(Glyphs2.Sync, "Server", "Its name on the internet, as on its certificate, such as trackvice.northwind.com. Add :port for another port than 443. One name per customer: nginx keeps only the first configuration for a name.", tServer));
            l.Add(Row(Glyphs2.Apps, "Folder", "The folder in the address: lower case letters, digits and -.", tFolder));
            l.Add(Row(Glyphs2.Apps, "Folder on the server", "Where nginx keeps the files.", tRoot));
            bMake.Enabled = !locked;
            l.Add(Row(Glyphs.Shield, locked ? "Links made" : "Make the links", makeText.Length > 0 ? makeText : "Makes an upload token for the devices and a viewer token for you, and the nginx configuration with them. Nothing is sent anywhere.", bMake));
            if (!locked) return;

            l.Add(new SectionTitle("The server"));
            l.Add(Row(Glyphs.Save, "nginx configuration", "Put it in /etc/nginx/conf.d/, set the paths of the certificate, then nginx -t and reload. It holds both tokens: keep it like a password. Delete files older than 30 days with a cron job.", new ButtonStrip(bCopy, bSave)));
            l.Add(Row(Glyphs.Save, "Or in Docker", "docker-compose.yml and nginx.conf in one folder: a pinned nginx image that runs without root and with a read-only system, the files in a volume. Put the certificate in certs, then docker compose up -d.", bDocker));
            l.Add(Row(Glyphs.Shield, "Disk space", "Anyone who copies the upload token from a device can fill the folder. Give it a filesystem of its own: Copy gives the commands for " + ReceiverLinks.DefaultQuotaGb + " GB at " + run.Root + ", before nginx starts (for Docker, see docker-compose.yml). Watch the free space: the server logs no token, and so no disk errors either.", bQuota));
            l.Add(Row(Glyphs.Search, "Check the server", CheckText(), bCheck));

            l.Add(new SectionTitle("Intune"));
            bGraph.Text = IntuneReady ? "Sign in again" : pending != null ? PendingLabel : "Sign in";
            l.Add(Row(Glyphs2.Sync, "Sign in to Intune", graphText.Length > 0 ? graphText : "To the customer's tenant, with DeviceManagementScripts.ReadWrite.All and Group.ReadWrite.All. Signing in changes nothing.", bGraph));
            List<ChoiceCard> cards = new List<ChoiceCard>();
            l.Add(Card(cards, ScriptTarget.NewGroup, "The group " + AddCustomerRun.GroupName + " (default)", "Every Autopilot device; only new enrollments install the agent."));
            l.Add(Card(cards, ScriptTarget.None, "Do not assign: I assign it in Intune myself", "For a test group first. The platform script is added without an assignment."));
            bAdd.Enabled = IntuneReady && !added && checks != null && ReceiverCheck.AllOk(checks);
            string addDesc = addText.Length > 0 ? addText : checks == null || !ReceiverCheck.AllOk(checks) ? "Check the server first: devices get the upload token only when it cannot read." : "Makes the customer code, adds the platform script " + ScriptNames.Name(run.Run.Customer) + " and saves the customer with the viewer link.";
            l.Add(Row(Glyphs2.Apps, added ? "Set up" : "Set up a customer", addDesc, bAdd));
            if (added && run.Run.Script.Length > 0)
                l.Add(Row(Glyphs2.Code, "Platform script", (run.Run.ScriptPath.Length > 0 ? "Saved as " + run.Run.ScriptPath + ". " : "Not saved on this PC. ") + "It holds the customer code: delete a saved file when you no longer need it.", new ButtonStrip(bScriptCopy, bScriptSave)));
        }

        void SaveScript()
        {
            if (demo) { note.Say("Save the script asks where to save the file, which holds the customer code.", false); return; }
            string path = AddCustomerUi.AskScriptPath(this, run.Run.Customer);
            if (path == null) return;
            try { AgentScript.Save(path, run.Run.Script); run.Run.ScriptPath = path; note.Say("Saved. The file holds the customer code: delete it when you no longer need it.", false); }
            catch (Exception ex) { note.Say("Not saved: " + ex.Message, true); }
            Rebuild();
        }

        ChoiceCard Card(List<ChoiceCard> cards, ScriptTarget target, string title, string desc)
        {
            ChoiceCard c = new ChoiceCard(title, desc);
            c.Group = cards;
            cards.Add(c);
            c.IsChosen = run.Run.Target == target;
            c.Chosen += delegate { if (run.Run.Target != target && !added) BeginInvoke((MethodInvoker)delegate { run.Run.Target = target; Rebuild(); }); };
            return c;
        }

        string CheckText()
        {
            if (checks == null) return "Writes one small file with the upload token and reads it with the viewer token, and checks that the upload token cannot read or list. Do it after nginx has the configuration.";
            StringBuilder b = new StringBuilder();
            foreach (ReceiverCheckLine x in checks) b.Append(x.Ok ? "✓ " : "✗ ").Append(x.Text).Append('\n');
            b.Append(ReceiverCheck.AllOk(checks) ? "The server is right." : "Fix the server and check again.");
            return b.ToString();
        }

        void Make()
        {
            if (busy) return;
            run.Customer = tName.Text.Trim();
            run.Server = tServer.Text.Trim();
            if (tFolder.Text.Trim().Length == 0) tFolder.Text = ReceiverCustomerRun.FolderFor(run.Customer);
            run.Folder = tFolder.Text.Trim();
            run.Root = tRoot.Text.Trim();
            try
            {
                run.MakeLinks(book);
                string cfg = run.Nginx;
                makeText = "Upload link and viewer link for " + run.Links.Server + "/" + run.Links.Folder + ", each with its own token. The configuration is below.";
                if (cfg.Length == 0) throw new StoreException("No configuration.");
            }
            catch (StoreException ex) { note.Say(ex.Message, true); return; }
            Rebuild();
        }

        void SaveConfig()
        {
            if (run.Links == null) return;
            using (SaveFileDialog d = new SaveFileDialog())
            {
                d.FileName = "trackvice-" + run.Links.Folder + ".conf";
                d.InitialDirectory = SecretFolder();
                d.Filter = "nginx configuration (*.conf)|*.conf";
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try { File.WriteAllText(d.FileName, run.Nginx.Replace("\n", "\r\n"), new UTF8Encoding(false)); note.Say("Saved. It holds both tokens: delete it when it is on the server.", false); }
                catch (Exception ex) { note.Say("Not saved: " + ex.Message, true); }
            }
        }

        // Under the user's own profile by default, not a shared folder: the files hold both tokens.
        static string SecretFolder()
        {
            try
            {
                string f = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TrackVice", "receiver");
                Directory.CreateDirectory(f);
                return f;
            }
            catch (Exception) { return ""; }
        }

        void SaveDocker()
        {
            if (run.Links == null) return;
            using (FolderBrowserDialog d = new FolderBrowserDialog())
            {
                d.Description = "The folder for docker-compose.yml and nginx.conf. nginx.conf holds both tokens.";
                d.SelectedPath = SecretFolder();
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    UTF8Encoding utf8 = new UTF8Encoding(false);
                    File.WriteAllText(Path.Combine(d.SelectedPath, "docker-compose.yml"), run.Links.DockerCompose(), utf8);
                    File.WriteAllText(Path.Combine(d.SelectedPath, "nginx.conf"), run.Links.DockerNginx(), utf8);
                    Directory.CreateDirectory(Path.Combine(d.SelectedPath, "certs"));
                    note.Say("Saved docker-compose.yml, nginx.conf and an empty certs folder. Copy them to the server; nginx.conf holds both tokens.", false);
                }
                catch (Exception ex) { note.Say("Not saved: " + ex.Message, true); }
            }
        }

        void Check()
        {
            if (busy || run.Links == null) return;
            ReceiverLinks links = run.Links;
            List<ReceiverCheckLine> got = null;
            Work("Checking " + links.Server + "...", delegate { got = ReceiverCheck.Run(links, http, DateTime.UtcNow); }, delegate { checks = got; }, null);
        }

        void SignInIntune()
        {
            if (busy && pending != null) { ShowCode(pending); return; }
            if (busy) return;
            WebSignIn s = SignIns.Get(web, null, "", IntuneSetup.Scopes);
            graphIn = s;
            SignIn(s, delegate (string text) { graphText = text; }, null, null, delegate { graphText = ""; graphIn = null; });
        }

        void AddCustomer()
        {
            if (busy || !IntuneReady || added || run.Links == null) return;
            OwnStorage own = OwnStorage.Load(secrets);
            if (own == null) { note.Say("Set up Hosted storage first.", true); return; }
            string publicKey = AddCustomerUi.PublicKey(keys);
            IntuneSetup api = new IntuneSetup(web, graphIn.Token);
            AddCustomerRun r = run.Run;
            Func<string> token = graphIn.Token;
            string account = graphIn.Account;
            Work("Adding the customer...", delegate
            {
                r.Tenant = api.Tenant() ?? "";
                // As Set up a customer: the sign-in must be to the customer's tenant, and a new one is confirmed by name and ID.
                AddCustomerUi.CheckTenant(this, book, r.Customer, r.Tenant, web, token, account, "Your own web server", demo);
                string tp = AddCustomerRun.TenantProblem(book, r.Customer, r.Tenant);
                if (tp != null) throw new SetupException(tp);
                r.MakeCode(own, publicKey);
                r.ToIntune(api, delegate
                {
                    if (demo) return true;
                    bool yes = false;
                    Invoke((MethodInvoker)delegate { yes = MessageBox.Show(this, "The platform script " + ScriptNames.Name(r.Customer) + " is already in this tenant.\n\nReplace its content with the script for " + r.Customer + "?", "Your own web server", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes; });
                    return yes;
                });
            }, delegate
            {
                if (!demo)
                {
                    r.SaveTo(book);
                    book.Save();
                    CustomerCodes.Save(secrets, r.Customer, r.Code.ToString());
                    // The script holds the customer code: it is written to a file only on Save the script.
                    if (r.IntuneDone) StaleScriptsUi.Done(r.Customer);
                }
                added = true;
                addText = string.Join(".\n", r.Done.ToArray()) + ".\nSaved " + r.Customer + " with the viewer link. Follow its devices in Devices > Devices with the TrackVice agent.";
            }, null);
        }
    }
}
