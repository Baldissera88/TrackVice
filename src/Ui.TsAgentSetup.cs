namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Windows.Forms;

    // Customers > Add the agent to a task sequence: makes the TrackVice package on the site and adds the two steps to a task sequence.
    sealed class TsAgentDialog : GuideForm
    {
        public const string DemoVersion = "1.5.1";
        public const string DemoSource = "\\\\cm01.contoso.com\\Sources\\TrackVice";
        public const string DemoServer = "cm01.contoso.com";

        readonly string customer, code;
        // Who the steps are for: a customer code, or a file share (which has none).
        readonly TsAgentTarget target;
        readonly TextBox tSource;
        readonly ComboBox cTs;
        readonly FlatButton bConnect, bPackage, bSteps, bUndo, bChange, bCopyNaa;
        readonly List<Toggle> gGroups = new List<Toggle>();
        Toggle gCodeFile, gReplace;
        bool changingSource;
        // The package on the site was just updated: the window says what happens next.
        bool updated;
        int handMade;
        TsAgentSetup setup;
        ISmsSite site;
        ITsFiles files;
        ITsCopies copies;
        TsAgentState st;
        string bootText = "", planText = "", lastText = "", connectText = "";
        bool lastBad, filling;
        TsCopy lastCopy;

        public TsAgentDialog(Theme t, string customer, string code, bool isDemo, string variant) : this(t, TsAgentTarget.ForCode(customer, code), isDemo, variant)
        {
        }

        public TsAgentDialog(Theme t, TsAgentTarget target, bool isDemo, string variant) : base("Add the agent to a task sequence", t, null, isDemo)
        {
            this.target = target ?? new TsAgentTarget();
            customer = this.target.Customer;
            code = this.target.IsShare ? null : this.target.Code;
            Size = new Size(Dpi.S(860), Dpi.S(760));
            tSource = Field(360, true);
            cTs = Combo(360, true);
            cTs.SelectedIndexChanged += Safe.Wrap(delegate { if (!filling) Pick(false); });
            bConnect = Button("Connect", delegate { Connect(variant); });
            bPackage = Button("Make the package", delegate { DoPackage(); });
            bPackage.Primary = true;
            bSteps = Button("Add the steps", delegate { DoSteps(); });
            bSteps.Primary = true;
            bUndo = Button("Undo", delegate { DoUndo(); });
            bChange = Button("Change\u2026", delegate { DoChange(); });
            bCopyNaa = Button("Copy", delegate
            {
                try { note.Say(Menus.Copy(string.Join("\r\n", ShareStorage.NetworkAccessLines(this.target.Share, null).ToArray())) ? "Copied. Replace DOMAIN\\NetworkAccessAccount with the account, then run it as administrator." : "It could not be copied.", false); }
                catch (ArgumentException ex) { note.Say(ex.Message, true); }
            });
            Add(body);
            Rebuild();
            if (demo) Connect(variant);
        }

        public static void Open(IWin32Window owner, Theme t, string customer, string code)
        {
            Open(owner, t, TsAgentTarget.ForCode(customer, code));
        }

        public static void Open(IWin32Window owner, Theme t, TsAgentTarget target)
        {
            using (TsAgentDialog d = new TsAgentDialog(t, target, false, null)) d.ShowDialog(owner);
        }

        string Server
        {
            get { return demo ? "cm01.contoso.com" : target.SmsServer ?? Prefs.Get("SccmServer", ""); }
        }

        bool Confirm(string question)
        {
            if (demo) return true;
            bool ok = false;
            Invoke((MethodInvoker)delegate
            {
                ok = MessageBox.Show(this, question, "Add the agent to a task sequence", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK;
            });
            return ok;
        }

        // Made-up site for the screenshots. "new": no package yet. "done": the steps are in.
        void MakeDemo(string variant)
        {
            bool made = variant != "new";
            MemorySmsSite s = MemorySmsSite.Demo(made, DemoSource);
            MemoryFiles f = new MemoryFiles();
            f.RunningVersion = DemoVersion;
            f.Folders[DemoSource] = new List<string>(new string[] { FileSys.ExeName });
            if (made) f.Versions[FileSys.ExeIn(DemoSource)] = variant == "done" || variant == "updated" ? DemoVersion : "1.4.0";
            // A package updated by this version holds the customer code, so the steps name its file.
            if (variant == "done" && code != null && TsAgentPackage.SafeCode(code)) f.Folders[DemoSource].Add(TsAgentPackage.CodeFileName(code));
            site = s;
            files = f;
            copies = new MemoryCopies();
            setup = new TsAgentSetup(site, files, copies, DemoVersion, Confirm); setup.UseCodeFile = demo || Prefs.Get("TsAgentCodeFile", "1") != "0";
            if (variant == "done" || variant == "updated")
            {
                updated = variant == "updated";
                TsResult r = setup.AddSteps("P0100231", "Windows 11 24H2 Standard", "P0100412", target);
                lastText = r.Text;
            }
        }

        void Connect(string variant)
        {
            if (busy) return;
            // For a customer that is not the one in use: its own folder, never the one saved for the site of the customer in use.
            CustomerWay recorded = demo ? null : CustomerWaysUi.Find(customer);
            string remembered = demo ? DemoSource : target.StartSource(Prefs.Get("TsAgentSource", ""), recorded == null ? null : recorded.TsSource);
            if (!demo && Server.Length == 0)
            {
                note.Say(target.SmsServer != null ? target.NoServerText : "Set the SMS Provider first: Settings > SCCM / on-premises.", true);
                return;
            }
            // Never to a server that was not confirmed on this PC.
            if (!demo && !SccmTrustUi.Confirm(this, Server)) { note.Say("Not connected to " + Server + ".", false); return; }
            TsAgentState s = null;
            Work("Connecting to the SMS Provider...", delegate
            {
                if (demo) MakeDemo(variant);
                else
                {
                    // The same connection as Set up a customer.
                    setup = TsAgentSetup.ConnectWmi(Server, target.SiteCode ?? Prefs.Get("SccmSite", ""), Program.Location, Program.Version, Confirm, Prefs.Get("TsAgentCodeFile", "1") != "0");
                    site = setup.Site;
                    copies = setup.Copies;
                }
                s = setup.Read(remembered);
            }, delegate
            {
                st = s;
                connectText = "Connected to " + site.Name + ".";
                filling = true;
                tSource.Text = st.Package != null && !string.IsNullOrEmpty(st.Package.SourcePath) ? st.Package.SourcePath : remembered;
                gGroups.Clear();
                foreach (SmsDpGroup g in st.Groups)
                {
                    Toggle tg = Kept(new Toggle());
                    tg.Changed += delegate { if (!filling) Rebuild(); };
                    gGroups.Add(tg);
                }
                cTs.Items.Clear();
                foreach (SmsTaskSequence q in st.Sequences) cTs.Items.Add(q.Name);
                if (cTs.Items.Count > 0) cTs.SelectedIndex = demo && cTs.Items.IndexOf("Windows 11 24H2 Standard") >= 0 ? cTs.Items.IndexOf("Windows 11 24H2 Standard") : 0;
                filling = false;
                Pick(true);
            }, delegate { setup = null; });
        }

        SmsTaskSequence Chosen()
        {
            int i = cTs.SelectedIndex;
            return st != null && i >= 0 && i < st.Sequences.Count ? st.Sequences[i] : null;
        }

        List<SmsDpGroup> ChosenGroups()
        {
            List<SmsDpGroup> l = new List<SmsDpGroup>();
            for (int i = 0; st != null && i < gGroups.Count && i < st.Groups.Count; i++)
                if (gGroups[i].On) l.Add(st.Groups[i]);
            return l;
        }

        string PackageId
        {
            get { return st != null && st.Package != null ? st.Package.PackageId : null; }
        }

        // Reads what the page says about the chosen task sequence. Runs away from the window.
        void Describe(string id)
        {
            string boot = "", plan = "";
            TsCopy c = null;
            if (id != null)
            {
                try { boot = setup.BootImageText(id); }
                catch (Exception ex) { boot = TsAgentPackage.Why(ex, "read the boot image"); }
                TsAgentTarget forPlan = target.IsShare || code != null ? target : TsAgentTarget.ForCode(customer, "<customer code>");
                try { TsAgentPlan tp = setup.PlanSteps(id, PackageId ?? TsAgentPackage.Name, forPlan); plan = tp.Text(); handMade = tp.HandMade; }
                catch (FormatException ex) { plan = "TrackVice could not read this task sequence: " + ex.Message; }
                catch (Exception ex) { plan = TsAgentPackage.Why(ex, "read the task sequence"); }
                c = setup.LastCopy(id);
            }
            bootText = boot;
            planText = plan;
            lastCopy = c;
        }

        void Pick(bool quiet)
        {
            SmsTaskSequence q = Chosen();
            if (q == null || setup == null) { Rebuild(); return; }
            if (quiet && !busy)
            {
                Describe(q.PackageId);
                Rebuild();
                return;
            }
            Work("Reading " + q.Name + "...", delegate { Describe(q.PackageId); }, null, null);
        }

        void DoPackage()
        {
            if (setup == null || busy) return;
            string src = tSource.Text.Trim();
            List<SmsDpGroup> g = ChosenGroups();
            TsResult r = null;
            string id = Chosen() != null ? Chosen().PackageId : null;
            bool there = st != null && st.Package != null;
            updated = false;
            Work("Working on the package...", delegate
            {
                r = setup.MakePackage(st, src, g, target);
                if (r.Done)
                {
                    st = setup.Read(src);
                    Describe(id);
                }
            }, delegate
            {
                lastText = r.Text;
                lastBad = !r.Done;
                updated = r.Done && there;
                if (r.Done && !demo) RememberSource(src);
                note.Say(r.Text, !r.Done);
            }, null);
        }

        void DoSteps()
        {
            SmsTaskSequence q = Chosen();
            if (setup == null || busy || q == null) return;
            TsResult r = null;
            string pkg = PackageId;
            updated = false;
            Work("Changing the task sequence...", delegate
            {
                r = setup.AddSteps(q.PackageId, q.Name, pkg, target);
                Describe(q.PackageId);
            }, delegate
            {
                lastText = r.Text;
                lastBad = !r.Done;
                // Customers shows how the devices of this customer are set up.
                if (r.Done && !demo) CustomerWaysUi.RecordTs(customer, q.Name, q.PackageId, Server, pkg);
                note.Say(r.Done ? "Done." : r.Text, !r.Done);
            }, null);
        }

        // Change… on the source folder: the first press opens the box, the second sets the package's source there.
        void DoChange()
        {
            if (setup == null || busy || st == null || st.Package == null) return;
            if (!changingSource)
            {
                changingSource = true;
                Rebuild();
                tSource.Focus();
                tSource.SelectAll();
                return;
            }
            string src = tSource.Text.Trim();
            TsResult r = null;
            string id = Chosen() != null ? Chosen().PackageId : null;
            updated = false;
            Work("Changing the source folder...", delegate
            {
                r = setup.ChangeSource(st, src, target);
                if (r.Done)
                {
                    st = setup.Read(src);
                    Describe(id);
                }
            }, delegate
            {
                lastText = r.Text;
                lastBad = !r.Done;
                if (r.Done) { changingSource = false; if (!demo) RememberSource(src); }
                note.Say(r.Text, !r.Done);
            }, null);
        }

        void DoUndo()
        {
            SmsTaskSequence q = Chosen();
            if (setup == null || busy || q == null) return;
            TsResult r = null;
            updated = false;
            Work("Putting the task sequence back...", delegate
            {
                r = setup.Undo(q.PackageId, q.Name);
                Describe(q.PackageId);
            }, delegate
            {
                lastText = r.Text;
                lastBad = !r.Done;
                if (r.Done && !demo) CustomerWaysUi.ForgetTs(customer, q.PackageId);
                note.Say(r.Done ? "Done." : r.Text, !r.Done);
            }, null);
        }

        // The folder is recorded for the customer of the window, and saved as the folder of this PC only for the customer in use.
        void RememberSource(string src)
        {
            if (target.SavesSource) Prefs.Set("TsAgentSource", src);
            CustomerWaysUi.RecordSource(customer, src);
        }

        protected override void Build(List<Control> l)
        {
            l.Add(new SectionTitle("Add the agent to a task sequence"));
            // An older package comes first: after a new TrackVice this is what the window is opened for.
            bool older = setup != null && st != null && st.Package != null && st.Older;
            if (st != null && st.Package != null)
            {
                bPackage.Text = "Update the package";
                bPackage.AutoWidth();
                if (older) l.Add(Row(Glyphs.Save, TsAgentWords.Older(st.PackageVersion, st.RunningVersion), TsAgentWords.OlderNote, bPackage));
                else if (updated) l.Add(Row(Glyphs.Info, "The package is updated", TsAgentWords.Next, null));
            }
            l.Add(Row(Glyphs2.Device, "For", target.Destination + (target.IsShare ? ". The steps start the agent with the share; devices upload there." : "."), null));
            l.Add(Row(Glyphs.Info, "What this does", "Makes a package with TrackVice.exe on the site, and adds two steps to a task sequence: one after Partition Disk for Windows PE and one after Setup Windows and ConfigMgr for Windows. Both continue on error. TrackVice shows what it will change and asks first, and keeps a copy of the task sequence so Undo can put it back. Set up a customer does the same in its Devices step; this window has more choices.", null));
            l.Add(Row(Glyphs2.Device, "SMS Provider", setup != null ? connectText : Server.Length > 0 ? Server + ". Connecting reads packages and task sequences; it changes nothing." : target.SmsServer != null ? target.NoServerText : "Not set. Settings > SCCM / on-premises saves the server.", setup != null ? null : bConnect));
            if (setup == null || st == null)
            {
                BuildByHand(l);
                return;
            }
            l.Add(new SectionTitle("1. The package"));
            bPackage.Text = st.Package == null ? "Make the package" : "Update the package";
            bPackage.AutoWidth();
            string state = st.Package == null
                ? "The package " + TsAgentPackage.Name + " is not on the site yet."
                : "The package " + st.Package.PackageId + " has TrackVice " + (st.PackageVersion ?? "(version unknown)") + ".";
            l.Add(Row(Glyphs.Save, "Package " + TsAgentPackage.Name, state + "\n" + setup.PackageText(st, tSource.Text.Trim(), ChosenGroups(), target), older ? null : bPackage));
            if (gCodeFile == null)
            {
                gCodeFile = Kept(new Toggle());
                gCodeFile.On = demo || Prefs.Get("TsAgentCodeFile", "1") != "0";
                gCodeFile.Changed += delegate
                {
                    if (setup != null) setup.UseCodeFile = gCodeFile.On;
                    if (!demo) Prefs.Set("TsAgentCodeFile", gCodeFile.On ? "1" : "0");
                    Pick(true);
                };
            }
            if (setup != null) setup.UseCodeFile = gCodeFile.On;
            if (target.IsShare)
            {
                l.Add(Row(Glyphs.Shield, "Nothing secret", TsAgentPlan.ShareLine, null));
                l.Add(Row(Glyphs.Info, "Windows PE", ShareStorage.NetworkAccessText + "\n" + string.Join("\n", SafeNaaLines().ToArray()), bCopyNaa));
            }
            else l.Add(Row(Glyphs.Shield, "Customer code in the package", (gCodeFile.On ? "On: the steps read the code from a file in the package. " : "Off: the code is in the command line of the steps. ") + TsAgentPackage.ExposureText, gCodeFile));
            string srcWarn = target.IsShare ? TsAgentSetup.UploadsInSource(tSource.Text, null, target.Share) : null;
            bChange.Text = changingSource ? "Use this folder" : "Change\u2026";
            bChange.AutoWidth();
            bChange.Primary = changingSource;
            l.Add(Row(Glyphs2.Code, "Source folder", (st.Package == null ? "A share the site server can read, apart from the upload share. TrackVice copies itself there as TrackVice.exe. It is remembered for next time." : changingSource ? "Type the new folder and choose Use this folder: TrackVice copies itself there, gives the package that folder and sends its content again. The package ID stays." : "Where the package has its files. Change\u2026 moves the package to another folder; its ID stays.") + (srcWarn != null ? "\n" + srcWarn : ""), st.Package == null ? (Control)tSource : changingSource ? (Control)new ButtonStrip(tSource, bChange) : new ButtonStrip(tSource, bChange)));
            tSource.Enabled = st.Package == null || changingSource;
            for (int i = 0; i < st.Groups.Count && i < gGroups.Count; i++)
                l.Add(Row(Glyphs2.Device, st.Groups[i].Name, "Distribution point group, " + st.Groups[i].Members + (st.Groups[i].Members == 1 ? " distribution point" : " distribution points") + ". Tick it to add the package.", gGroups[i]));
            l.Add(new SectionTitle("2. The task sequence"));
            l.Add(Row(Glyphs2.Apps, "Task sequence", st.Sequences.Count > 0 ? "The two steps go into this one." : "The site has no task sequences.", cTs));
            if (Chosen() != null)
            {
                l.Add(Row(Glyphs.Info, "Boot image", bootText, null));
                string problem = target.Problem;
                bool ready = problem == null && PackageId != null;
                bSteps.Enabled = ready && !busy;
                string why = problem != null ? "\n" + problem : PackageId == null ? "\nMake the package first." : "";
                l.Add(Row(Glyphs2.Code, "Steps", planText + why, bSteps));
                if (handMade > 0 || (gReplace != null && gReplace.On))
                {
                    if (gReplace == null)
                    {
                        gReplace = Kept(new Toggle());
                        gReplace.Changed += delegate { if (setup != null) setup.ReplaceHandMade = gReplace.On; Pick(true); };
                    }
                    l.Add(Row(Glyphs.Shield, "Replace hand-made steps", "A step made by hand already starts the agent. Off: it is left, and no second step is added there, so the agent does not start twice. On: TrackVice sets it to its own step, after you confirm.", gReplace));
                }
                if (lastCopy != null)
                {
                    bUndo.Enabled = !busy;
                    l.Add(Row(Glyphs.Save, "Undo", "Puts back the task sequence as it was on " + lastCopy.Time.ToString("d MMMM yyyy HH:mm") + ". Copies are in " + copies.Folder + ".", bUndo));
                }
            }
            if (lastText.Length > 0) l.Add(Row(lastBad ? Glyphs.Shield : Glyphs.Info, lastBad ? "Not done" : "Last result", lastText, null));
            BuildByHand(l);
        }

        List<string> SafeNaaLines()
        {
            try { return ShareStorage.NetworkAccessLines(target.Share, null); }
            catch (ArgumentException) { return new List<string>(); }
        }

        // The manual way, for a site that TrackVice cannot change.
        void BuildByHand(List<Control> l)
        {
            l.Add(new SectionTitle("By hand"));
            FlatButton copy = Kept(SmallButton("Copy", delegate
            {
                if (target.IsShare)
                {
                    if (target.Problem != null) { note.Say(target.Problem, true); return; }
                    note.Say(Menus.Copy(target.Command(false)) ? "Copied the command line." : "The command line could not be copied.", false);
                    return;
                }
                if (code == null) { note.Say("Customers > Set up a customer makes the customer code.", true); return; }
                if (!demo && !TsAgentPackage.SafeCode(code)) { note.Say(TsAgentPackage.BadCode, true); return; }
                note.Say(Menus.Copy(TsAgentPackage.CommandLine(code)) ? "Copied the command line." : "The command line could not be copied.", false);
            }));
            l.Add(Row(Glyphs2.Code, "Run Command Line, with the TrackVice package",
                target.IsShare ? target.Command(false) + "\nIt names the file share of " + customer + "." : code != null ? "With the customer code of " + customer + ". Copy puts the whole command on the clipboard." : "Customers > Set up a customer makes the customer code.", copy));
            l.Add(new KeyTable(false,
                new string[] { "After Partition Disk", "Starts the agent in Windows PE. The boot image needs WinPE-NetFx." },
                new string[] { "After Setup Windows and ConfigMgr", "Starts the agent again in Windows." },
                new string[] { "On every one of these steps", "Tick Continue on error on the Options tab." }));
        }
    }
}
