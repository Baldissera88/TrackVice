namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Drawing;
    using System.IO;
    using System.Windows.Forms;
    using Microsoft.Win32;

    // Security check of this PC: one click reads the folders, the update key, the sign-ins and the policy, and each line
    // says the one thing to do. Below it, what TrackVice keeps on this PC, and Forget a device.
    sealed class PcSecurityDialog : GuideForm
    {
        public const string Shot = "security-check";
        // What the main window opens after this one closed.
        public string After;
        readonly RecentStore recent;
        readonly Func<PcFacts> read;
        List<CheckLine> lines;
        List<LocalDataItem> kept;
        PcFacts facts;
        TextBox forgetBox;
        ForgetPlan plan;
        bool shotForget;

        PcSecurityDialog(Theme t, RecentStore recent, Func<PcFacts> read, bool isDemo)
            : base("Security check of this PC", t, YourStorageUi.Web, isDemo)
        {
            this.recent = recent;
            this.read = read;
            Size = new Size(Dpi.S(820), Dpi.S(700));
            Add(body);
            Shown += delegate { if (lines == null) RunChecks(); };
            Rebuild();
        }

        public static PcSecurityDialog ForLive(Theme t, RecentStore recent)
        {
            Func<PcFacts> r = delegate
            {
                OwnStorage own = OwnStorage.Load(YourStorageUi.Secrets);
                using (LiveRegistry reg = new LiveRegistry())
                    return PcProbe.Read(Program.Location, LocalData.Root, new DpapiKeyStore().Where, reg, PrefNames(), own != null, own != null && own.KeyKept, Program.IsAdmin);
            };
            return new PcSecurityDialog(t, recent, r, false);
        }

        // Made-up facts: the folder is open to Users, the account key is kept, two customers are signed in.
        public static PcSecurityDialog ForDemo(Theme t, string select)
        {
            Func<PcFacts> r = delegate
            {
                PcFacts f = new PcFacts();
                f.Me = "S-1-5-21-1-2-3-1001";
                f.ExePath = @"C:\Program Files\TrackVice\TrackVice.exe";
                f.ExeFolder = new List<AceFact>();
                f.ExeFolder.Add(AceFact.Make(AclFacts.AdminsSid, "BUILTIN\\Administrators", true, true, true));
                f.ExeFolder.Add(AceFact.Make("S-1-5-32-545", "BUILTIN\\Users", true, true, false));
                f.DataFolder = @"C:\Users\anna\AppData\Local\TrackVice";
                f.DataThere = true;
                f.DataAces = new List<AceFact>();
                f.DataAces.Add(AceFact.Make(f.Me, "CONTOSO\\anna", true, true, true));
                f.DataAces.Add(AceFact.Make(AclFacts.SystemSid, "NT AUTHORITY\\SYSTEM", true, true, true));
                if (select != "clean") f.DataAces.Add(AceFact.Make("S-1-5-32-545", "BUILTIN\\Users", true, true, false));
                f.KeyPath = f.DataFolder + @"\agent-update-key.bin";
                f.KeyHead = new byte[] { 1, 0, 0, 0, 0xD0, 0x8C, 0x9D, 0xDF, 0x01, 0x15, 0xD1, 0x11, 0x8C, 0x7A, 0x00, 0xC0, 0x4F, 0xC2, 0x97, 0xEB };
                f.StorageSetUp = true;
                f.StorageKeyKept = select != "clean";
                f.SignedIn = new List<string>(new string[] { "Contoso", "Fabrikam" });
                return f;
            };
            PcSecurityDialog d = new PcSecurityDialog(t, new RecentStore(null), r, true);
            d.shotForget = select == "forget";
            d.RunChecks();
            if (d.shotForget) d.Shown += delegate { d.ScrollToEnd(); };
            return d;
        }

        static List<string> PrefNames()
        {
            List<string> l = new List<string>();
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\TrackVice"))
                    if (k != null) l.AddRange(k.GetValueNames());
            }
            catch (Exception) { }
            return l;
        }

        protected override void Build(List<Control> l)
        {
            l.Add(new SectionTitle("This PC"));
            if (lines == null)
            {
                l.Add(new StatusCard(StatusCard.Kinds.Waiting, "Checking…", "TrackVice reads the permissions of its folders, the update signature, the kept sign-ins and the policy. Nothing is changed."));
                return;
            }
            CheckLevel o = SetupCheck.Overall(lines);
            StatusCard.Kinds k = o == CheckLevel.Bad ? StatusCard.Kinds.Problem : o == CheckLevel.Warn ? StatusCard.Kinds.Waiting : StatusCard.Kinds.Good;
            FlatButton again = SmallButton("Check again", delegate { RunChecks(); });
            FlatButton copy = CopyButton("result", delegate { return PcSecurity.Text(lines); });
            l.Add(new StatusCard(k, PcSecurity.Headline(lines), "Each line says what to do. Checking reads only; a button changes one thing after you confirm it.", again, copy));
            foreach (CheckLine line in lines) l.Add(LineRow(line));

            l.Add(new SectionTitle("What TrackVice keeps on this PC"));
            FlatButton open = SmallButton("Open folder", delegate { OpenFolder(); });
            open.Outline = true;
            l.Add(Row(Glyphs2.Folder, "Your TrackVice folder", (facts != null ? facts.DataFolder : LocalData.Root) + ". Settings, customers, links and sign-ins are in the registry under " + Prefs.Location + ", the secrets encrypted for your Windows account. docs/PRIVACY.md lists every place.", open));
            if (kept != null)
                foreach (LocalDataItem i in kept)
                {
                    string size = i.There ? (i.Files > 1 ? i.Files + " files, " : "") + LocalData.Size(i.Bytes) : "Not there";
                    SettingRow r = Row(Glyphs.Info, i.Name + " · " + size, i.What + ". Kept: " + i.Kept + ".", null);
                    l.Add(r);
                }

            l.Add(new SectionTitle("Forget a device on this PC"));
            if (forgetBox == null)
            {
                forgetBox = Field(240, false);
                forgetBox.AccessibleName = "Device name";
                if (shotForget) forgetBox.Text = "CONTOSO-LT0417";
            }
            FlatButton find = Button("Find", delegate { FindDevice(); });
            find.Outline = true;
            Panel p = Kept(new Panel());
            p.Height = forgetBox.Height;
            p.Width = forgetBox.Width + find.Width + Dpi.S(8);
            if (forgetBox.Parent != p) p.Controls.Add(forgetBox);
            if (find.Parent != p) p.Controls.Add(find);
            forgetBox.Location = new Point(0, 0);
            find.Location = new Point(forgetBox.Width + Dpi.S(8), 0);
            l.Add(Row(Glyphs2.Device, "Device name", "Removes the device from the recent devices and the device lists of Overview, its note and the copies of its logs on this PC. Its uploads in the storage are deleted by the storage's lifecycle rule; docs/PRIVACY.md says how to delete them now.", p));
            if (plan != null)
            {
                FlatButton go = plan.Any ? SmallButton("Forget", delegate { ForgetDevice(); }) : null;
                if (go != null) go.Primary = true;
                l.Add(Row(Glyphs.Info, plan.Device, plan.Text() + (plan.Any ? "." : ""), go));
            }
        }

        SettingRow LineRow(CheckLine line)
        {
            Control action = null;
            if (line.ActionId.Length > 0)
            {
                CheckLine x = line;
                FlatButton b = SmallButton(line.Action, delegate { Act(x); });
                b.Primary = line.Level == CheckLevel.Bad;
                if (!b.Primary) b.Outline = true;
                b.AccessibleDescription = line.Title;
                action = b;
            }
            string glyph = line.Level == CheckLevel.Good ? Glyphs.Shield : Glyphs.Info;
            SettingRow r = Row(glyph, PcSecurity.LevelText(line.Level) + " · " + line.Title, line.Detail, action);
            r.Marked = line.Level == CheckLevel.Bad || line.Level == CheckLevel.Warn;
            r.AccessibleName = PcSecurity.LevelText(line.Level) + ": " + line.Title;
            r.AccessibleDescription = line.Detail;
            return r;
        }

        void RunChecks()
        {
            if (busy) return;
            PcFacts f = null;
            List<LocalDataItem> inv = null;
            Work("Checking this PC...", delegate
            {
                f = read();
                inv = demo ? DemoInventory() : LocalData.Inventory(LocalData.Root);
            }, delegate
            {
                facts = f;
                lines = PcSecurity.Check(f);
                kept = inv;
                if (shotForget) FindDevice();
            }, delegate { lines = new List<CheckLine>(); });
        }

        static List<LocalDataItem> DemoInventory()
        {
            List<LocalDataItem> l = LocalData.Inventory(Path.Combine(Path.GetTempPath(), "TrackVice-demo-none"));
            long[] sizes = { 41000, 12800, 900, 8400000, 30500, 22000, 0, 0, 2100, 2400 };
            int[] files = { 1, 1, 1, 214, 3, 2, 0, 0, 1, 1 };
            for (int i = 0; i < l.Count && i < sizes.Length; i++)
            {
                l[i].There = files[i] > 0;
                l[i].Bytes = sizes[i];
                l[i].Files = files[i];
            }
            return l;
        }

        void Act(CheckLine line)
        {
            if (busy) return;
            switch (line.ActionId)
            {
                case PcSecurity.DoSignOutAll:
                    if (demo) { note.Say("Deletes the kept Intune sign-ins of every customer on this PC, the Key Vault sign-in and the names read from Intune.", false); break; }
                    if (MessageBox.Show(this, PcSecurity.SignOutAllQuestion(facts), Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) break;
                    int n = MainForm.SignOutEverywhere(PrefNames());
                    note.Say(n > 0 ? "Signed out everywhere on this PC." : "No sign-in was kept.", false);
                    RunChecks();
                    break;
                case PcSecurity.DoLockData:
                    if (demo) { note.Say("Locks " + facts.DataFolder + " to you, SYSTEM and administrators.", false); break; }
                    if (MessageBox.Show(this, "Lock " + facts.DataFolder + " to your account, SYSTEM and administrators? Other accounts lose access to it and to what is in it.", Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) break;
                    string me = facts.Me, folder = facts.DataFolder;
                    Work("Changing the permissions of " + folder + "...", delegate { PcProbe.LockFolder(folder, me); }, delegate { note.Say("The folder is locked.", false); RunChecksLater(); }, null);
                    break;
                case PcSecurity.DoStorage:
                    if (demo) { note.Say("Opens Settings > Agents and updates.", false); break; }
                    After = line.ActionId;
                    Close();
                    break;
            }
        }

        void RunChecksLater()
        {
            BeginInvoke((MethodInvoker)delegate { RunChecks(); });
        }

        void OpenFolder()
        {
            string f = LocalData.Root;
            if (demo || !Directory.Exists(f)) { note.Say(demo ? "Opens " + f + "." : "Nothing is kept in " + f + " yet.", false); return; }
            string show = LaunchGuard.ExplorerArgument(f);
            try { if (show != null) Process.Start(LaunchGuard.ExplorerPath, show); } catch (Exception) { }
        }

        void FindDevice()
        {
            string d = forgetBox == null ? (shotForget ? "CONTOSO-LT0417" : "") : forgetBox.Text.Trim();
            if (d.Length == 0) { note.Say("Type the device name first.", false); return; }
            if (demo)
            {
                plan = new ForgetPlan();
                plan.Device = d;
                plan.Recent = 1;
                plan.Note = true;
                plan.LogFolders.Add(Path.Combine(DeviceLogs.Root, d + "-6d9a1f0e"));
            }
            else plan = LocalData.Plan(d, recent, DeviceNotes.Current, DeviceLogs.Root, new OverviewListCache(OverviewListCache.DefaultFolder));
            Rebuild();
        }

        void ForgetDevice()
        {
            if (plan == null || !plan.Any || busy) return;
            if (demo) { note.Say("Removes " + plan.Text() + ".", false); return; }
            if (MessageBox.Show(this, "Remove " + plan.Text() + " of " + plan.Device + " from this PC?", Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            ForgetPlan p = plan;
            List<string> left = null;
            Work("Forgetting " + p.Device + "...", delegate { left = LocalData.Forget(p, recent, DeviceNotes.Current, DeviceLogs.Root, new OverviewListCache(OverviewListCache.DefaultFolder)); }, delegate
            {
                plan = null;
                note.Say(left.Count == 0 ? p.Device + " is forgotten on this PC." : left.Count + " folder(s) could not be deleted. A log may be open in another program.", left.Count > 0);
                RunChecksLater();
            }, null);
        }
    }

    public sealed partial class MainForm
    {
        // Help > Security check of this PC, the command palette, Settings and Check my setup.
        void OpenPcSecurity()
        {
            string after;
            using (PcSecurityDialog d = PcSecurityDialog.ForLive(theme, Recent))
            {
                d.ShowDialog(this);
                after = d.After;
            }
            if (DropSignIn()) Status("Signed out of Intune for every customer on this PC, and of the Key Vault.");
            if (after == PcSecurity.DoStorage) OpenSettings(SettingsCatalog.Storage, null);
        }

        // At start, away from the window: copies of device logs past their days, and downloads.log past its year.
        void TidyLocalData()
        {
            if (start.Shot != null) return;
            // Default is what lists are kept under before there is a customer.
            List<string> names = new List<string>();
            names.Add(CustomerBook.DefaultName);
            foreach (Customer c in CustomerUi.Book.All) names.Add(c.Name);
            // Customers that could not be read are not gone: then only the age of a list counts.
            if (!CustomerUi.Book.Read) names = null;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate { LocalData.Tidy(LocalData.Root, names, DateTime.UtcNow); });
        }
    }
}
