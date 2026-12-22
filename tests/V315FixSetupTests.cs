namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    // 3.1.5: setup with fewer things to read. The Storage step is one sentence with Change, the File share step can check
    // this PC and says what that does not check, and the main path uses plain words.
    public static class V315FixSetupTests
    {
        public static void Run()
        {
            StorageSentence();
            StorageFold();
            Regions();
            Probe();
            ProbeWords();
            PlainWords();
            EmptyDevices();
            ByHandFiles();
        }

        static StoragePlan Plan()
        {
            StoragePlan p = new StoragePlan();
            p.ForCustomer = true;
            p.Subscription = new AzureSubscription();
            p.Subscription.Id = "4f6c2e1a-0000-4000-8000-000000000001";
            p.Subscription.Name = "Contoso Production";
            p.AccountName = "stcontosotv01";
            p.ResourceGroup = "rg-trackvice-contoso-weu";
            p.Region = "westeurope";
            p.NewGroup = false;
            p.RetentionDays = 30;
            return p;
        }

        static void StorageSentence()
        {
            StoragePlan p = Plan();
            string t = StorageSummary.Sentence(p);
            T.Check(t.StartsWith("In Azure, West Europe: the storage account stcontosotv01 in the resource group rg-trackvice-contoso-weu", StringComparison.Ordinal), "storage: one sentence says what is made: " + t);
            T.Check(t.Contains("subscription Contoso Production"), "storage: and in which subscription");
            T.Check(t.Contains("Uploads are deleted after 30 days"), "storage: and how long uploads are kept");
            T.Check(t.IndexOf("published", StringComparison.OrdinalIgnoreCase) < 0 && t.IndexOf("update key", StringComparison.OrdinalIgnoreCase) < 0 && t.IndexOf("history records", StringComparison.OrdinalIgnoreCase) < 0, "storage: no inside words");
            T.Check(t.IndexOf('\n') < 0, "storage: one paragraph");
            T.Eq(StorageSummary.MakeTitle, StorageSummary.Title(p), "storage: the title says it will be made");
            p.NewGroup = true;
            T.Check(StorageSummary.Sentence(p).Contains("rg-trackvice-contoso-weu (new)"), "storage: a new resource group says so");
            p.RetentionDays = 365;
            T.Check(StorageSummary.Sentence(p).Contains("deleted after 1 year"), "storage: the days chosen under Change show in the sentence");
            p.Region = "swedencentral";
            T.Check(StorageSummary.Sentence(p).StartsWith("In Azure, Sweden Central: ", StringComparison.Ordinal), "storage: the region chosen under Change shows");
            // A storage account that is there is used, and nothing says it is made.
            StoragePlan e = Plan();
            e.Existing = new AzureAccount();
            e.Existing.Name = "stcontosotv01";
            e.Existing.ResourceGroup = "rg-trackvice-contoso-weu";
            string u = StorageSummary.Sentence(e);
            T.Eq(StorageSummary.UseTitle, StorageSummary.Title(e), "storage: an account that is there is used");
            T.Check(u.Contains("stcontosotv01") && u.Contains("It is there already") && u.IndexOf("(new)", StringComparison.Ordinal) < 0, "storage: the sentence says it is there: " + u);
            T.Check(u.IndexOf("West Europe", StringComparison.Ordinal) < 0, "storage: no region is claimed for an account that was not read for one");
            T.Eq("", StorageSummary.Sentence(null), "storage: no plan, no words");
            // Without a subscription name the sentence still reads.
            StoragePlan n = Plan();
            n.Subscription = null;
            T.Check(StorageSummary.Sentence(n).IndexOf("subscription", StringComparison.Ordinal) < 0 && StorageSummary.Sentence(n).Contains("rg-trackvice-contoso-weu."), "storage: no subscription, no dangling word");
        }

        static void StorageFold()
        {
            StoragePlan p = Plan();
            T.Check(StorageSummary.Folded(p, false), "fold: the default is the one sentence");
            T.Check(!StorageSummary.Folded(p, true), "fold: Change opens the settings");
            T.Check(!StorageSummary.Folded(null, false), "fold: nothing to fold without a plan");
            T.Check(StorageSummary.ChangeButton.StartsWith("Change", StringComparison.Ordinal) && StorageSummary.ChangeButton != StorageSummary.DoneButton, "fold: one button, Change, and Done when open");
            // A name that cannot be used opens the settings by itself, so the problem and its box are in view.
            NamingContext ctx = new NamingContext();
            ctx.Customer = "Contoso";
            p.Names = NamePlan.ForStorage(ctx, NamingPattern.Of(null));
            T.Check(p.Names.Problem() == null && StorageSummary.Folded(p, false), "fold: good names stay folded");
            p.Names.Edit(NameKind.StorageAccount, "Not A Name!");
            T.Check(p.Names.Problem() != null, "fold: the name is refused");
            T.Check(!StorageSummary.Folded(p, false), "fold: a name to change is never hidden behind the sentence");
        }

        static void Regions()
        {
            T.Eq("West Europe", StorageSummary.RegionName("westeurope"), "region: the default");
            T.Eq("West Europe", StorageSummary.RegionName(" West Europe "), "region: as typed");
            T.Eq("North Europe", StorageSummary.RegionName("NorthEurope"), "region: any case");
            T.Eq("brazilsouth", StorageSummary.RegionName("brazilsouth"), "region: one that is not in the list is shown as Azure writes it");
            T.Eq("", StorageSummary.RegionName(null), "region: none");
            T.Eq("West Europe", StorageSummary.RegionName(Arm.DefaultRegion), "region: the region setup uses by default has a name");
        }

        static void Probe()
        {
            DateTime at = new DateTime(2026, 12, 22, 14, 2, 0, DateTimeKind.Local);
            string dir = Path.Combine(Path.GetTempPath(), "tv315-probe-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                // A folder that is not there is said, and not made.
                ShareProbeResult none = ShareProbe.Run(dir, "CONTOSO\\ada", at);
                T.Eq(ShareProbeResult.NoFolder, none.State, "probe: a folder that is not there");
                T.Check(!Directory.Exists(dir), "probe: the check makes no folder");
                T.Check(none.Text.Contains("Nothing was written") && none.Text.Contains("14:02") && none.Text.Contains("CONTOSO\\ada"), "probe: it says so, when and as whom: " + none.Text);

                Directory.CreateDirectory(dir);
                ShareProbeResult ok = ShareProbe.Run(dir + Path.DirectorySeparatorChar, "CONTOSO\\ada", at);
                T.Eq(ShareProbeResult.Ok, ok.State, "probe: this PC can write: " + ok.Text);
                T.Eq("This PC can write there", ok.Title, "probe: the title speaks of this PC only");
                T.Check(ok.Text.Contains("wrote a test file") && ok.Text.Contains("deleted it") && ok.Text.Contains(dir), "probe: what was done: " + ok.Text);
                T.Eq(0, Directory.GetFileSystemEntries(dir).Length, "probe: nothing is left in the folder");
                T.Check(!ok.LeftFile, "probe: no file left");
                T.Check(ShareProbe.IsFor(ok, dir) && ShareProbe.IsFor(ok, " " + dir + Path.DirectorySeparatorChar), "probe: the result is of this path");
                T.Check(!ShareProbe.IsFor(ok, dir + "2") && !ShareProbe.IsFor(null, dir), "probe: another path in the box is not checked");

                // A path that is a file cannot hold a test file.
                string file = Path.Combine(dir, "a-file.txt");
                File.WriteAllText(file, "x");
                ShareProbeResult blocked = ShareProbe.Run(file, "", at);
                T.Check(blocked.State == ShareProbeResult.NoFolder || blocked.State == ShareProbeResult.Failed, "probe: a file is no folder");
                T.Check(blocked.State != ShareProbeResult.Ok, "probe: and never Ok");
                File.Delete(file);
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
            ShareProbeResult bad = ShareProbe.Run("not a path", "", at);
            T.Eq(ShareProbeResult.BadPath, bad.State, "probe: not a path");
            T.Check(bad.Text.Length > 0 && bad.Title == "Not checked", "probe: it says what is wrong with the path");
            ShareProbeResult empty = ShareProbe.Run("", null, at);
            T.Eq(ShareProbeResult.BadPath, empty.State, "probe: an empty box");
        }

        static void ProbeWords()
        {
            // Before the check: what it does, and that it is about this PC.
            string ask = ShareProbe.RowText(null);
            T.Check(ask.Contains("this PC") && ask.Contains("not what the devices may do"), "probe words: the row says whose rights are checked");
            // After the check, whatever came out: what was not checked, who the devices write as and what that needs.
            ShareProbeResult ok = ShareProbe.Sample(@"\\fs01\TrackVice\Northwind");
            string t = ShareProbe.RowText(ok);
            T.Check(t.StartsWith(ok.Text, StringComparison.Ordinal), "probe words: the result first");
            T.Check(t.Contains("Not checked: the devices"), "probe words: then what was not checked");
            T.Check(t.Contains("computer account") && t.Contains("SYSTEM") && t.Contains("network access account"), "probe words: who the devices write as");
            T.Check(t.Contains("Permissions") && t.Contains("Only a first device shows"), "probe words: what that needs, and how it shows");
            foreach (string claim in new string[] { "devices can write", "Devices can write", "the devices may write", "permissions are right", "Permissions are right" })
                T.Check(t.IndexOf(claim, StringComparison.Ordinal) < 0 && ask.IndexOf(claim, StringComparison.Ordinal) < 0, "probe words: nothing is claimed for the devices: " + claim);
            T.Check(ok.Text.Contains(@"\\fs01\TrackVice\Northwind") && ok.State == ShareProbeResult.Ok, "probe words: the sample of the demo names its path");
            // The commands the row points to are the ones for the computer accounts.
            string icacls = ShareStorage.IcaclsText(@"\\fs01\TrackVice\Northwind");
            T.Check(icacls.Contains("Domain Computers"), "probe words: Permissions gives the computer accounts their right");
        }

        // Friction 9: inside words leave the main path where a plain one says the same.
        static void PlainWords()
        {
            SetupWizardState s = new SetupWizardState();
            s.Destination = SetupDestinations.Azure;
            s.Place = SetupWizard.PlaceCustomer;
            string storage = SetupWords.Next(s, SetupWizard.Storage, false);
            T.Check(storage.Contains("puts TrackVice there for the devices to download") && storage.IndexOf("publish", StringComparison.OrdinalIgnoreCase) < 0, "words: the Storage step does not say publish: " + storage);
            string customer = SetupWords.Next(s, SetupWizard.Customer, false);
            T.Check(customer.IndexOf("customer code", StringComparison.OrdinalIgnoreCase) < 0, "words: the Customer step does not name the customer code: " + customer);
            string happens = SetupWays.Happens(SetupWays.Intune, "Contoso");
            T.Check(happens.StartsWith("TrackVice adds a script in Intune", StringComparison.Ordinal), "words: a script in Intune: " + happens);
            T.Check(happens.Contains(ScriptNames.Name("Contoso")) && happens.Contains("under Platform scripts"), "words: with its name and where to find it in Intune");
            T.Check(SetupWays.Happens(SetupWays.Intune, "").IndexOf("()", StringComparison.Ordinal) < 0, "words: no empty brackets without a customer");
            string needs = SetupWays.Needs(SetupWays.Intune, SetupDestinations.Azure);
            T.Check(needs.IndexOf("platform script", StringComparison.OrdinalIgnoreCase) < 0 && needs.Contains("Intune Administrator"), "words: what Intune needs names the role, the exact word of Intune: " + needs);
            // The plan of the storage, shown when Change is open.
            StoragePlan p = Plan();
            foreach (string line in p.Lines())
                T.Check(line.IndexOf("update key", StringComparison.OrdinalIgnoreCase) < 0 && line.IndexOf("is published", StringComparison.OrdinalIgnoreCase) < 0, "words: the plan has no update key and no published: " + line);
            bool signed = false;
            foreach (string line in p.Lines()) if (line.Contains("signed by this PC")) signed = true;
            T.Check(signed, "words: it still says that this PC signs what the devices download");
        }

        // Friction 12: an empty Devices page says the next step.
        static void EmptyDevices()
        {
            OverviewSnapshot none = new OverviewSnapshot();
            string t = DeviceRows.EmptyText(none, false, TimeRange.Default);
            T.Check(t.StartsWith(DeviceRows.NothingSetUp, StringComparison.Ordinal), "empty devices: the first step stays");
            T.Check(t.Contains("Intune list") && t.Contains("nothing installed"), "empty devices: and where devices read from Intune are: " + t);
            OverviewSnapshot some = new OverviewSnapshot();
            some.Agents = true;
            string week = DeviceRows.EmptyText(some, false, TimeRange.Week);
            T.Check(week.StartsWith("No devices in the last 7 days.", StringComparison.Ordinal), "empty devices: the range is said first: " + week);
            T.Check(week.Contains("a few minutes after its setup starts") && week.Contains("longer range at the top right"), "empty devices: then when a device shows and where older ones are");
            string year = DeviceRows.EmptyText(some, false, TimeRange.Year);
            T.Check(year.StartsWith("No devices in the last 12 months.", StringComparison.Ordinal) && year.IndexOf("longer range", StringComparison.Ordinal) < 0, "empty devices: the longest range offers no longer one: " + year);
            T.Eq("No device matches.", DeviceRows.EmptyText(some, true, TimeRange.Week), "empty devices: a search is as before");
            T.Eq("Reading the devices\u2026", DeviceRows.EmptyText(null, false, TimeRange.Week), "empty devices: reading is as before");
            T.Check(DeviceRows.RangeHint(null).Length > 0, "empty devices: no range is the default range");
        }

        // A PC that cannot reach the site: the files for the package are saved from the Devices step itself.
        sealed class Files : ITsFiles
        {
            public readonly List<string> Written = new List<string>();
            public string Text = "", Exe = "C:\\Program Files\\TrackVice\\TrackVice.exe";
            public bool There = true;
            public string RunningExe { get { return Exe; } }
            public bool FolderExists(string folder) { return There; }
            public List<string> FilesIn(string folder) { return new List<string>(Written); }
            public void CopyExe(string exe, string folder) { Written.Add(FileSys.ExeName); }
            public void WriteText(string folder, string name, string text) { Written.Add(name); Text = text; }
            public string VersionOf(string exe) { return null; }
        }

        static void ByHandFiles()
        {
            const string code = "tv1:made-up-code-of-contoso";
            TsAgentTarget azure = TsAgentTarget.ForCode("Contoso", code);
            Files f = new Files();
            List<string> names = TsByHandFiles.Save(f, "D:\\Sources\\TrackVice", azure);
            T.Eq(2, names.Count, "by hand: TrackVice.exe and the file with the code");
            T.Eq(FileSys.ExeName, names[0], "by hand: the program first");
            T.Eq(TsAgentPackage.CodeFileName(code), names[1], "by hand: the file the command names");
            T.Check(azure.Command(true).EndsWith(names[1], StringComparison.Ordinal), "by hand: the command above names that very file");
            T.Eq(code + "\r\n", f.Text, "by hand: the file holds the code as the package of TrackVice does");
            string said = TsByHandFiles.Said(names, "D:\\Sources\\TrackVice");
            T.Check(said.Contains("holds the customer code") && said.IndexOf(code, StringComparison.Ordinal) < 0, "by hand: it warns, and never shows the code: " + said);
            // A share customer has no code: only the program.
            TsAgentTarget share = new TsAgentTarget();
            share.Customer = "Fabrikam";
            share.Share = "\\\\fs01\\TrackVice\\Fabrikam";
            Files g = new Files();
            List<string> one = TsByHandFiles.Save(g, "D:\\Sources\\TrackVice", share);
            T.Check(one.Count == 1 && one[0] == FileSys.ExeName && g.Text == "", "by hand, share: only TrackVice.exe");
            T.Check(TsByHandFiles.Said(one, "D:\\x").IndexOf("customer code", StringComparison.Ordinal) < 0, "by hand, share: no warning about a code");
            // What can go wrong is said, and nothing is written.
            Files gone = new Files();
            gone.There = false;
            bool threw = false;
            try { TsByHandFiles.Save(gone, "Q:\\nowhere", azure); } catch (SetupException) { threw = true; }
            T.Check(threw && gone.Written.Count == 0, "by hand: a folder that is not there");
            Files noExe = new Files();
            noExe.Exe = "";
            threw = false;
            try { TsByHandFiles.Save(noExe, "D:\\x", azure); } catch (SetupException) { threw = true; }
            T.Check(threw && noExe.Written.Count == 0, "by hand: no TrackVice.exe to copy");
            TsAgentTarget bad = TsAgentTarget.ForCode("Contoso", "tv1:bad\" & calc");
            Files none = new Files();
            threw = false;
            try { TsByHandFiles.Save(none, "D:\\x", bad); } catch (SetupException) { threw = true; }
            T.Check(threw && none.Written.Count == 0, "by hand: a code that is no code is not written to a file");
            // The row tells the whole way and names no window the person cannot find.
            string row = TsByHandFiles.RowText(false);
            T.Check(row.Contains("Save the package files") && row.Contains(TsAgentPackage.Name) && row.Contains("I add the steps by hand"), "by hand: the row tells the way in order");
            T.Check(row.IndexOf("Advanced", StringComparison.Ordinal) < 0 && row.IndexOf("task sequence window", StringComparison.Ordinal) < 0, "by hand: no window that is not there");
            T.Check(TsByHandFiles.RowText(true).IndexOf("customer code", StringComparison.Ordinal) < 0, "by hand, share: the row names no code");
        }
    }
}
