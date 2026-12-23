namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Drawing;
    using System.Globalization;
    using System.IO;
    using System.Text.RegularExpressions;
    using System.Windows.Forms;
    using Microsoft.Win32;

    // Settings > Data and privacy > Remove TrackVice from this PC: Remove for the customers you choose (or none), Hosted
    // storage with the same rules, then every setting, key and cache of TrackVice on this PC, and how to uninstall it.
    sealed class RemoveAllDialog : OffboardForm
    {
        public const string Shot = "removeall";
        public const string Word = "TrackVice";
        readonly CustomerBook book;
        readonly ISecretStore secrets;
        readonly bool live;
        readonly OwnStorage own;
        readonly FlatButton bUninstall;

        public RemoveAllDialog(Theme t, CustomerBook book, IWeb web, ISecretStore secrets, bool isDemo) : base("Remove TrackVice from this PC", t, web, isDemo)
        {
            this.book = book;
            this.secrets = secrets;
            live = book == CustomerUi.Book && !isDemo;
            own = OwnStorage.Load(secrets);
            bUninstall = Button("Uninstall after closing", delegate { Uninstall(); });
            Add(body);
            Rebuild();
        }

        public static void Open(IWin32Window owner, Theme t)
        {
            using (RemoveAllDialog d = new RemoveAllDialog(t, CustomerUi.Book, YourStorageUi.Web, YourStorageUi.Secrets, false))
            {
                d.Shown += delegate
                {
                    OwnStorage o = OwnStorage.Load(YourStorageUi.Secrets);
                    if (o != null && SignIns.Has(d.web, Arm.ClientId, o.Tenant, Arm.Scope)) d.SignInOwn();
                };
                d.ShowDialog(owner);
            }
        }

        protected override string ConfirmWord
        {
            get { return Word; }
        }

        protected override bool ShowDevices
        {
            get { return true; }
        }

        protected override void Header(List<Control> l)
        {
            l.Add(new SectionTitle("Remove TrackVice from this PC"));
            l.Add(Row(Glyphs.Info, "What this does", "First, remove the customers you leave, one by one: that stops their links and removes what TrackVice made for them in Intune, Azure and Configuration Manager. Then Read shows Hosted storage and what TrackVice keeps on this PC, with a switch per item. Last, it tells you how to uninstall TrackVice.", null));
            l.Add(new SectionTitle("Customers"));
            if (book.Count == 0) l.Add(Row(Glyphs.Info, "No customers left", "Nothing of a customer is kept on this PC.", null));
            foreach (Customer c in book.All)
            {
                Customer one = c;
                FlatButton b = SmallButton("Remove…", delegate { RemoveOne(one); });
                b.AccessibleDescription = "Remove " + c.Name;
                Kept(b);
                l.Add(Row(Glyphs2.Device, c.Name, CustomerUi.Summary(c) + "\nRemove " + c.Name + " to stop its links and remove what TrackVice made for it. A customer left here is only forgotten on this PC, and its links keep working.", b));
            }
            if (own != null)
            {
                l.Add(new SectionTitle("Hosted storage"));
                l.Add(OwnSignInRow(own, "In your browser, as an account with Contributor on " + own.Account + ". Read then shows its containers; the account and rg-trackvice are offered only when they hold nothing but TrackVice's."));
            }
            l.Add(new SectionTitle("Read"));
        }

        // Hosted storage is the only sign-in of this page: Azure.
        protected override void SignInFor(OffboardNeed need)
        {
            if (need == OffboardNeed.Azure && own != null) SignInOwn();
        }

        protected override void OwnSignedInNow()
        {
            SignedInNow();
        }

        void RemoveOne(Customer c)
        {
            if (busy || running) return;
            if (demo) { note.Say("In the demo, Remove opens the guided removal of " + c.Name + ". Nothing is changed.", false); return; }
            using (RemoveCustomerDialog d = new RemoveCustomerDialog(theme, c, book, web, secrets, false)) d.ShowDialog(this);
            plan = null;
            Rebuild();
        }

        protected override OffboardPlan ReadPlan()
        {
            OffboardPlan p = new OffboardPlan();
            p.Name = "TrackVice on this PC";
            p.ReadUtc = DateTime.UtcNow;
            Func<DateTime> now = delegate { return DateTime.UtcNow; };
            if (own != null)
            {
                string who = ownIn != null && !string.IsNullOrEmpty(ownIn.Account) ? ownIn.Account : !string.IsNullOrEmpty(own.Tenant) ? own.Tenant : own.Account;
                if (OwnSignedIn)
                {
                    try
                    {
                        List<OffboardItem> l = OffboardStorage.PlanHostedAccount(OwnArm(), web, own, delegate { return OwnWithKey(own); }, now, VaultAddress() != null);
                        foreach (OffboardItem i in l) if (i.Offered) i.Uses(OffboardNeed.Azure, who, false);
                        p.AddRange(l);
                        // Each step checks that the Azure sign-in is still in the tenant Hosted storage was read in.
                        p.Tenants[OffboardNeed.Azure] = OffboardTenant.Of("Azure", delegate { WebSignIn o = ownIn; if (o == null) throw OffboardSignIn.Missing(OffboardNeed.Azure, ""); return o.Token(); }, false, "", "");
                    }
                    catch (Exception ex)
                    {
                        string m = Secrets.Mask(LaunchGuard.Hide(ex.Message) ?? ex.Message);
                        p.Add(OffboardItem.Hand(OffboardArea.Hosted, 12, "hosted-read", "Hosted storage " + own.Account + " could not be read", m.TrimEnd('.') + ". Read again, or remove it in the Azure portal"));
                    }
                }
                else p.Add(OffboardItem.Wait(OffboardArea.Hosted, 12, "hosted-signin", "Stop every link of Hosted storage " + own.Account,
                    "After the sign-in TrackVice reads " + own.Account + " and shows its links, containers and data, each with its own switch. Without it, Hosted storage stays as it is in Azure and its links keep working until they expire", false, OffboardNeed.Azure, who));
            }
            List<string> names = new List<string>();
            foreach (Customer c in book.All) names.Add(c.Name);
            if (names.Count > 0)
            {
                ISettingStore set = live ? (ISettingStore)new PrefsSettingStore() : new MemorySettingStore();
                CustomerBook b = book;
                ISecretStore sec = secrets;
                bool l = live;
                OffboardItem f = OffboardItem.Do(OffboardArea.ThisPc, 85, "forget-customers", "Forget " + string.Join(", ", names.ToArray()) + " on this PC",
                    "Only on this PC: their links keep working, and what TrackVice made for them stays. Remove a customer above to stop its links first.", true,
                    delegate
                    {
                        int n = 0;
                        foreach (string name in names) { OffboardLocal.Forget(b, sec, set, name, l ? RemoveCustomerDialog.ForgetHere : (Action<string>)null); n++; }
                        return "Forgot " + n + (n == 1 ? " customer" : " customers") + (l ? "" : " (demo: nothing on this PC was changed)");
                    });
                f.AfterAll = true;
                p.Add(f);
            }
            string vault = VaultAddress();
            if (!string.IsNullOrEmpty(vault))
                p.Add(OffboardItem.Hand(OffboardArea.ThisPc, 86, "vault-kept", "The Key Vault " + vault, "The secrets in it stay, because other PCs get their customers from it. Remove a customer above to delete its secret, or delete the secrets in the Azure portal"));
            List<LocalDataItem> inv = LocalData.Inventory(LocalData.Root);
            long bytes = 0;
            int files = 0;
            foreach (LocalDataItem i in inv) if (i.There) { bytes += i.Bytes; files += Math.Max(1, i.Files); }
            OffboardItem s = OffboardItem.Do(OffboardArea.ThisPc, 95, "settings", "Delete every TrackVice setting of your Windows account",
                "The registry key " + Prefs.Location + ": options, the customer list, Hosted storage, the kept sign-ins and the encrypted links and customer codes.", true,
                delegate { return DeleteSettings(); });
            s.AfterAll = true;
            p.Add(s);
            OffboardItem d = OffboardItem.Do(OffboardArea.ThisPc, 96, "folder", "Delete " + FolderText,
                "Names from Intune, downloaded logs, references, task sequence copies, the update signature and the rest: " + (files == 0 ? "nothing there now" : files + (files == 1 ? " file, " : " files, ") + LocalData.Size(bytes)) + ".", true,
                delegate { return DeleteFolder(); });
            d.AfterAll = true;
            p.Add(d);
            return p;
        }

        string VaultAddress()
        {
            string v = live ? new PrefsSettingStore().Get("VaultAddress") : demo ? "contoso-vault" : null;
            return string.IsNullOrEmpty(v) ? null : v;
        }

        string DeleteSettings()
        {
            SignIns.Clear();
            if (live) SignInKeeper.CloseAll();
            if (!live) return "Deleted the settings (demo: nothing on this PC was changed)";
            Prefs.Reset();
            // Nothing is written again before TrackVice closes, such as the window position when it closes.
            Prefs.Off = true;
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\TrackVice"))
                if (k != null) throw new SetupException("The registry key " + Prefs.Location + " could not be deleted. Delete it in Registry Editor.");
            return "Deleted " + Prefs.Location + ", and signed out of every sign-in of this run. TrackVice writes no setting again until it is started again";
        }

        string DeleteFolder()
        {
            if (!live) return "Deleted the folder (demo: nothing on this PC was changed)";
            return OffboardFolder.Delete(LocalData.Root, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TrackVice"));
        }

        // The folder as the page shows it: the demo shows a Windows path on every system.
        string FolderText
        {
            get { return demo ? ShownPath.User + @"\AppData\Local\TrackVice" : LocalData.Root; }
        }

        protected override void Footer(List<Control> l)
        {
            l.Add(new SectionTitle("Uninstall TrackVice"));
            string code;
            string text = Uninstaller.Find(out code);
            if (demo) text = ShownPath.MapText(text, ShownPath.Roots());
            if (code != null) l.Add(Row(Glyphs2.Reset, "Uninstall after closing", text, bUninstall));
            else l.Add(Row(Glyphs.Info, "Uninstall", text, null));
        }

        void Uninstall()
        {
            string code;
            Uninstaller.Find(out code);
            if (code == null) return;
            if (demo) { note.Say("In the demo, TrackVice would close and Windows would start removing it.", false); return; }
            if (MessageBox.Show(this, "Close TrackVice and remove it with Windows Installer? Windows asks for administrator rights.", "Uninstall TrackVice", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            string err = Uninstaller.StartAfterExit(code);
            if (err != null) { note.Say(err, true); return; }
            Application.Exit();
        }

        // ---------- the demo ----------

        public static RemoveAllDialog ForShot(Theme t, string select)
        {
            MemorySecrets sec = YourStorageUi.DemoSecrets();
            RemoveAllDialog d = new RemoveAllDialog(t, CustomerBook.Demo(), new DemoOffboardWeb(), sec, true);
            d.SignInOwn();
            d.note.Say("", false);
            if (select == "plan" || select == "result")
            {
                d.plan = d.ReadPlan();
                d.Rebuild();
            }
            if (select == "result")
            {
                d.step = Step.Run;
                d.RunPlan();
            }
            return d;
        }
    }

    // How TrackVice is removed from the PC: Windows Installer when the MSI installed it, else by deleting the exe.
    public static class Uninstaller
    {
        static readonly Regex RxCode = new Regex(@"^\{[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}\}$", RegexOptions.CultureInvariant);

        // The text for the page; code: the product code of the MSI, or null.
        public static string Find(out string code)
        {
            code = ProductCode();
            string exe = Program.Location ?? "TrackVice.exe";
            if (code != null) return "TrackVice cannot remove itself while it runs. This starts Windows Installer's removal as soon as TrackVice has closed (product code " + code + "). The same as Apps > Installed apps > TrackVice > Uninstall.";
            return "TrackVice cannot remove itself while it runs, and it was not installed with the MSI. Close it, then delete " + exe + ". Installed with winget: winget uninstall TrackVice.";
        }

        // The product code of TrackVice in the uninstall list of Windows, when Windows Installer installed it.
        public static string ProductCode()
        {
            foreach (RegistryView v in new RegistryView[] { RegistryView.Registry64, RegistryView.Registry32 })
                foreach (RegistryHive h in new RegistryHive[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
                {
                    try
                    {
                        using (RegistryKey b = RegistryKey.OpenBaseKey(h, v))
                        using (RegistryKey u = b.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall"))
                        {
                            if (u == null) continue;
                            foreach (string n in u.GetSubKeyNames())
                            {
                                if (!RxCode.IsMatch(n)) continue;
                                using (RegistryKey k = u.OpenSubKey(n))
                                {
                                    if (k == null) continue;
                                    object name = k.GetValue("DisplayName"), wi = k.GetValue("WindowsInstaller");
                                    if (string.Equals(Convert.ToString(name, CultureInfo.InvariantCulture), "TrackVice", StringComparison.OrdinalIgnoreCase) && wi is int && (int)wi == 1) return n.ToUpperInvariant();
                                }
                            }
                        }
                    }
                    catch (Exception) { }
                }
            return null;
        }

        // Waits for this TrackVice to end, then runs msiexec /x with the product code. Null when it started.
        public static string StartAfterExit(string code)
        {
            if (code == null || !RxCode.IsMatch(code)) return "The product code is not one.";
            string ps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe");
            string msi = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "msiexec.exe");
            int pid = Process.GetCurrentProcess().Id;
            string cmd = "Wait-Process -Id " + pid.ToString(CultureInfo.InvariantCulture) + " -ErrorAction SilentlyContinue; Start-Process -FilePath '" + msi + "' -ArgumentList '/x','" + code + "'";
            try
            {
                ProcessStartInfo si = new ProcessStartInfo(ps, "-NoProfile -NonInteractive -WindowStyle Hidden -Command \"" + cmd + "\"");
                si.UseShellExecute = false;
                si.CreateNoWindow = true;
                Process.Start(si);
                return null;
            }
            catch (Exception ex) { return "Windows Installer could not be started: " + ex.Message; }
        }
    }
}
