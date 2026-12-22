namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.0.2 after the merge: the places one package left to another, and the new-user pictures.
    public static class V302IntegrateTests
    {
        static readonly DateTime Now = new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc);

        public static void Run()
        {
            ClassicOverall();
            OfficeDemo();
            ReportsHidden();
            CheckDemoStorage();
            HiddenRename();
            LookupJoin();
            WordsEverywhere();
            NewUserWords();
            CleanCheck();
            PublishRow();
            GetStartedCount();
            OldWaysMenu();
            GetStartedMenus();
            CleanNoMeta();
            OfficeChoice();
        }

        // Finding 1: a customer storage place without a link is one line, and the long text is behind More.
        static void PublishRow()
        {
            UpdateLocation l = new UpdateLocation();
            l.Account = "stcontosotv01"; l.Container = "trackvice-agent"; l.Key = "https://stcontosotv01.blob.core.windows.net/trackvice-agent";
            string missing = UpdateLocations.MissingText(l, null);
            T.Check(missing.Length > 150, "publish row: the full text is long");
            string shortText = PublishAccess.ShortMissing(missing);
            T.Eq("Choose Sign in to Azure and get access.", shortText, "publish row: one short line");
            T.Check(shortText.IndexOf('\n') < 0, "publish row: no line break");
            T.Eq("The link has no access token. Make it under Shared access tokens in the portal, with Read, Create and Write.", PublishAccess.ShortMissing("The link has no access token. Make it under Shared access tokens in the portal, with Read, Create and Write."), "publish row: other problems stay as they are");
            string line = PublishAccess.LinkLine(l, "Contoso");
            T.Check(line.IndexOf('\n') < 0 && line.Length < 110 && line.EndsWith(".", StringComparison.Ordinal) && line.IndexOf("..", StringComparison.Ordinal) < 0, "publish row: the link row is one line: " + line);
            T.Check(PublishAccess.ManualSteps(l).Contains("Shared access tokens"), "publish row: the steps are still there for More");
            string ui = System.IO.File.ReadAllText(Src("Ui.Publish.cs"));
            T.Check(ui.Contains("r.LinkRow.More = PublishAccess.ManualSteps(p)"), "publish row: the steps are behind More");
        }

        // Finding 2: the count says SCCM is optional, unless SCCM is in use: then it counts.
        static void GetStartedCount()
        {
            GetStartedState st = new GetStartedState();
            st.HostedForNew = false;
            List<GetStartedStep> steps = GetStarted.Steps(st);
            T.Eq(3, steps.Count, "count: three rows");
            T.Eq("0 of 2 done \u00b7 SCCM is optional", GetStarted.Progress(steps), "count: SCCM is optional");
            st.SccmSide = true;
            steps = GetStarted.Steps(st);
            T.Eq("0 of 3 done", GetStarted.Progress(steps), "count: SCCM set counts");
            T.Eq("SCCM task sequence", steps[2].Title, "count: no (optional) in the title when it counts");
            st.SccmSide = false;
            st.TaskSequenceAdded = true;
            steps = GetStarted.Steps(st);
            T.Eq("1 of 3 done", GetStarted.Progress(steps), "count: an agent in a task sequence counts and is done");
        }

        // Finding 3: the older ways stay in the Advanced menu only on a PC that used them.
        static void OldWaysMenu()
        {
            List<Customer> none = new List<Customer>();
            T.Check(!OldWays.AddCustomerUsed(false, none) && !OldWays.NewCustomerUsed(none), "old ways: a new PC sees neither");
            Customer made = new Customer { Name = "Contoso", AgentLocation = "https://x.blob.core.windows.net/c?sig=made-up", Names = new CustomerNames() };
            List<Customer> one = new List<Customer>(); one.Add(made);
            T.Check(!OldWays.NewCustomerUsed(one), "old ways: a customer made by Set up a customer does not bring New customer with links");
            T.Check(!OldWays.AddCustomerUsed(false, one), "old ways: no Hosted storage, no Add customer");
            T.Check(OldWays.AddCustomerUsed(true, one), "old ways: Hosted storage with a customer keeps Add customer");
            T.Check(!OldWays.AddCustomerUsed(true, none), "old ways: Hosted storage without a customer hides Add customer");
            Customer old = new Customer { Name = "Fabrikam", AgentLocation = "https://x.blob.core.windows.net/c?sig=made-up" };
            one.Add(old);
            T.Check(OldWays.NewCustomerUsed(one), "old ways: a customer made the old way keeps New customer with links");
            string ui = System.IO.File.ReadAllText(Src("Ui.SetupWizard.cs"));
            T.Check(ui.Contains("OldWays.NewCustomerUsed(saved)") && ui.Contains("OldWays.AddCustomerUsed("), "old ways: the Advanced menu asks");
        }

        // Finding 4: the classic Devices menu and Help open the same Get started page.
        static void GetStartedMenus()
        {
            string dev = System.IO.File.ReadAllText(Src("Ui.Devices.cs"));
            string help = System.IO.File.ReadAllText(Src("Ui.Welcome.cs"));
            T.Check(dev.Contains("\"Get started…\", delegate { OpenGetStartedPage(); }"), "get started: Devices menu opens the page");
            T.Check(help.Contains("\"Get started\", delegate { OpenGetStartedPage(); }"), "get started: Help opens the page");
            T.Check(help.Contains("ShowWelcome(WelcomePage.Checklist)"), "get started: the page is the checklist");
        }

        // Finding 10: a session without the computer metadata is listed by its blob name.
        static void CleanNoMeta()
        {
            FakeCleanStore s = new FakeCleanStore();
            s.Put("trackvice", "sessions/nwind-7.json.gz", "updated", Now.AddDays(-3).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"), "items", "4", "done", "4");
            s.Put("trackvice", "sessions/nwind-8.json.gz", "computer", "NWIND-8");
            s.Put("trackvice", "logs/nwind-7.zip");
            CleanInventory inv = CleanInventory.Read(s, CleanTarget.CustomerStorage("stcontosotv01"));
            List<CleanDevice> d = inv.Devices(Now);
            T.Eq(2, d.Count, "clean up: both sessions are listed");
            T.Check(d.Exists(delegate (CleanDevice x) { return x.Name == "nwind-7"; }), "clean up: a session without metadata is named from its blob");
            T.Check(d.Exists(delegate (CleanDevice x) { return x.Name == "NWIND-8"; }), "clean up: a session with metadata keeps its computer name");
            CleanUpPlan plan = CleanUpPlan.Build(inv, "Contoso", d.FindAll(delegate (CleanDevice x) { return x.Name == "nwind-7"; }), null, false);
            int found = 0;
            foreach (CleanStep step in plan.Steps) found += step.Found;
            T.Eq(2, found, "clean up: its session and log are in the plan");
        }

        // Finding 11: with two Office-type apps and one Office item, the app that says Microsoft 365 takes it.
        static void OfficeChoice()
        {
            Session s = new Session();
            Add(s, "office:11111111-1111-1111-1111-111111111111", "Microsoft 365 Apps for enterprise", Kinds.Office, Phases.DeviceSetup, State.Succeeded);
            ExpectedSet set = new ExpectedSet();
            set.Source = ExpectedSources.Intune;
            set.Apps.Add(new ExpectedApp { Id = "22222222-2222-2222-2222-222222222222", Name = "Visio Professional", Kind = Kinds.Office });
            set.Apps.Add(new ExpectedApp { Id = "33333333-3333-3333-3333-333333333333", Name = "Microsoft 365 Apps for Windows 10", Kind = Kinds.Office });
            ExpectedApps.Merge(s, set, Now, true);
            Item office = s.Find("office:11111111-1111-1111-1111-111111111111");
            T.Eq("Microsoft 365 Apps for Windows 10", ExpectedApps.TitleOf(office), "office: the Microsoft 365 app names the Office item");
            int holders = 0;
            foreach (Item i in s.Items) if (i.Expected && i.Name == "Visio Professional") holders++;
            T.Eq(1, holders, "office: Visio shows as not on the device yet");
        }

        sealed class Web : IWeb
        {
            public readonly List<string> Calls = new List<string>();
            public int CheckStatus = 200, DeleteStatus = 202;
            public WebReply Send(WebCall c)
            {
                Calls.Add(c.Method + " " + c.Url);
                if (c.Method == "DELETE") return new WebReply(DeleteStatus, "");
                return new WebReply(CheckStatus, "<EnumerationResults><Blobs></Blobs><NextMarker/></EnumerationResults>");
            }
        }

        // Clean up checks the container it deletes in before anything: Hosted storage's customer container, not trackvice.
        // A refused check deletes nothing.
        static void CleanCheck()
        {
            AzureAccount a = new AzureAccount();
            a.Name = "contosohosted";
            a.BlobEndpoint = "https://contosohosted.blob.core.windows.net/";
            OwnStorage own = OwnStorage.Make(a, Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("made-up key")), "Contoso Production", Now);
            Web w = new Web();
            new AzureCleanStore(w, own, delegate { return Now; }, "tv-contoso").Check();
            T.Check(w.Calls.Count == 1 && w.Calls[0].Contains("/tv-contoso?restype=container"), "clean check: Hosted storage checks the customer's container: " + (w.Calls.Count > 0 ? w.Calls[0] : ""));
            Web c = new Web();
            new AzureCleanStore(c, own, delegate { return Now; }).Check();
            T.Check(c.Calls.Count == 1 && c.Calls[0].Contains("/" + Arm.Sessions + "?restype=container"), "clean check: customer storage checks trackvice");
            Web refused = new Web();
            refused.CheckStatus = 403;
            CleanUpPlan plan = new CleanUpPlan();
            plan.Target = CleanTarget.HostedStorage("tv-contoso");
            CleanStep st = new CleanStep();
            st.Kind = CleanKinds.Sessions;
            st.Remaining.Add(new CleanBlob { Container = "tv-contoso", Name = "sessions/a.json.gz" });
            st.Found = 1;
            plan.Steps.Add(st);
            CleanUpRun.Run(plan, new AzureCleanStore(refused, own, delegate { return Now; }, "tv-contoso"), null, null);
            bool deleted = false;
            foreach (string x in refused.Calls) if (x.StartsWith("DELETE", StringComparison.Ordinal)) deleted = true;
            T.Check(!deleted && plan.Blocked.Length > 0 && st.State == CleanState.Failed, "clean check: a refused link deletes nothing");
        }

        // What a new user reads on an empty Devices page and in Clean up's plan, and the Help menu's Quick start.
        static void NewUserWords()
        {
            OverviewSnapshot none = new OverviewSnapshot();
            // 3.1.5: the same first step, then where the devices read from Intune are.
            T.Check(DeviceRows.EmptyText(none, false, TimeRange.Default).StartsWith("Nothing set up yet. Choose Set up a customer on the Customers page.", StringComparison.Ordinal), "empty devices: one next step");
            OverviewSnapshot some = new OverviewSnapshot();
            some.Agents = true;
            T.Check(DeviceRows.EmptyText(some, false, TimeRange.Default).StartsWith("No devices ", StringComparison.Ordinal), "empty devices: set up, nothing in the range");
            T.Eq("No device matches.", DeviceRows.EmptyText(some, true, TimeRange.Default), "empty devices: a search");
            T.Eq("Reading the devices\u2026", DeviceRows.EmptyText(null, false, TimeRange.Default), "empty devices: reading");
            CleanLocalCounts c = new CleanLocalCounts();
            c.Recent = 4;
            c.ListRows = 9;
            T.Eq("Forgets 4 recent devices, 9 rows of the Overview list.", c.Forgets(), "clean up: the line on this PC");
            T.Eq("Nothing is kept on this PC for these devices.", new CleanLocalCounts().Forgets(), "clean up: nothing on this PC");
            string welcome = System.IO.File.ReadAllText(Src("Ui.Welcome.cs"));
            T.Check(welcome.Contains("\"Quick start, on GitHub\"") && welcome.Contains("docs/QUICKSTART.md"), "help: Quick start is in the Help menu");
            T.Check(!welcome.Contains("\"Follow this device\""), "welcome: one name, Follow this PC");
            string cust = System.IO.File.ReadAllText(Src("Ui.Customers.cs"));
            T.Check(cust.Contains("SmallButton(\"Check my setup\"") && !cust.Contains("SmallButton(\"Check\""), "customers: the button is Check my setup");
        }

        // A renamed customer keeps its hidden devices.
        static void HiddenRename()
        {
            HiddenDevices h = new HiddenDevices(null);
            h.Hide("Contoso", new string[] { "CONTOSO-1", "CONTOSO-2" });
            h.Hide("Contoso Ltd", new string[] { "CONTOSO-3" });
            T.Eq(2, h.Rename("Contoso", "Contoso Ltd"), "rename: two devices move");
            T.Eq(0, h.Count("Contoso"), "rename: the old name has none");
            T.Eq(3, h.Count("Contoso Ltd"), "rename: the new name has all three");
            T.Eq(0, h.Rename("Fabrikam", "Fabrikam 2"), "rename: a customer with none moves none");
            T.Eq(3, h.Rename("contoso ltd", "Contoso Ltd."), "rename: case is ignored");
            T.Check(h.Is("Contoso Ltd.", "CONTOSO-1"), "rename: still hidden under the new name");
            T.Eq(0, h.Rename("", "X"), "rename: no name, nothing");
        }

        // The status line after reading names from Intune: a Graph message without an end mark is its own sentence.
        static void LookupJoin()
        {
            LookupResult r = new LookupResult();
            r.Apps = 0;
            r.Problems.Add("Apps: An error has occurred");
            r.Problems.Add("Scripts: Forbidden.");
            string s = r.Summary();
            T.Eq("Read from Intune: 0 app names. Apps: An error has occurred. Scripts: Forbidden.", s, "lookup: one sentence per part");
            T.Check(!s.Contains("..") && !s.Contains(". ."), "lookup: no double full stop");
            T.Eq("", new LookupResult().Summary(), "lookup: nothing read, nothing said");
        }

        // Words the packages handed to each other: no file of the app says the old Settings section or a bare New links button.
        static void WordsEverywhere()
        {
            string dir = System.IO.Path.GetDirectoryName(Src("Ui.MainForm.cs"));
            System.Text.RegularExpressions.Regex bare = new System.Text.RegularExpressions.Regex("\"New (agent )?links\"");
            System.Text.RegularExpressions.Regex oldScript = new System.Text.RegularExpressions.Regex("\"[^\"\\r\\n]*platform script TrackVice agent[ \".,]");
            int files = 0;
            foreach (string f in System.IO.Directory.GetFiles(dir, "*.cs"))
            {
                // The agent script keeps its words until the next agent change (owner's decision).
                if (f.EndsWith("AgentScriptTemplate.cs", StringComparison.Ordinal)) continue;
                files++;
                string t = System.IO.File.ReadAllText(f);
                T.Check(!t.Contains("Hosted storage and agents"), "words: the Settings section is Agents and updates in " + System.IO.Path.GetFileName(f));
                T.Check(!bare.IsMatch(t), "words: no bare New links in " + System.IO.Path.GetFileName(f));
                T.Check(!oldScript.IsMatch(t), "words: the platform script has its real name in " + System.IO.Path.GetFileName(f));
            }
            T.Check(files > 100, "words: the sources were found");
        }

        static Item Add(Session s, string key, string name, string kind, string phase, State st)
        {
            Item i = new Item();
            i.Key = key;
            i.Name = name;
            i.Kind = kind;
            i.PhaseKey = phase;
            i.State = st;
            i.FirstUtc = Now.AddMinutes(-40);
            i.LastUtc = Now.AddMinutes(-20);
            i.StateUtc = Now.AddMinutes(-20);
            if (States.IsComplete(i.State)) i.EndUtc = Now.AddMinutes(-20);
            s.Items.Add(i);
            s.Index(i);
            Phase p = s.FindPhase(phase);
            if (p == null)
            {
                p = new Phase();
                p.Key = phase;
                p.Name = Phases.Name(phase);
                p.Order = Phases.Order(phase);
                s.Phases.Add(p);
                s.Index(p);
            }
            p.Items.Add(i);
            return i;
        }

        // The classic hero card and the compact strip follow the head card of the new layout: an expected app that has not
        // shown does not keep a finished deployment Waiting.
        static void ClassicOverall()
        {
            Session s = new Session();
            Add(s, "app:a", "7-Zip", Kinds.Win32App, Phases.IntuneApps, State.Succeeded);
            Add(s, "app:b", "Contoso VPN", Kinds.Win32App, Phases.IntuneApps, State.Succeeded);
            Item x = Add(s, ExpectedApps.KeyPrefix + "c", "Contoso Intranet", Kinds.Win32App, Phases.IntuneApps, State.Pending);
            x.Expected = true;
            T.Eq(State.Succeeded, WatchHead.Overall(s, false), "overall: the placeholder does not hold the head");
            T.Eq(State.Succeeded, WatchHead.StripState(s), "compact: Done as the head card says");
            x.Expected = false;
            T.Eq(State.Pending, WatchHead.StripState(s), "compact: a real item still waiting is Waiting");
            Add(s, "app:d", "Timesheet", Kinds.Win32App, Phases.IntuneApps, State.Failed);
            T.Eq(State.Failed, WatchHead.StripState(s), "compact: a failure first");
            T.Eq(State.Pending, WatchHead.StripState(new Session()), "compact: nothing yet is Waiting, as before");
            // The classic window uses the same rule: no count of its own that includes placeholders.
            string main = System.IO.File.ReadAllText(Src("Ui.MainForm.cs"));
            T.Check(main.Contains("State os = WatchHead.Overall(s, engine.NewsStopped);"), "classic: the hero card uses WatchHead.Overall");
            T.Check(!main.Contains("s.CountComplete == total) os = State.Succeeded"), "classic: the old count is gone");
        }

        static string Src(string name)
        {
            string dir = AppDomain.CurrentDomain.BaseDirectory;
            for (int k = 0; k < 6 && dir != null; k++)
            {
                string p = System.IO.Path.Combine(System.IO.Path.Combine(dir, "src"), name);
                if (System.IO.File.Exists(p)) return p;
                dir = System.IO.Path.GetDirectoryName(dir.TrimEnd('/', '\\'));
            }
            return System.IO.Path.Combine("src", name);
        }

        // --demo office: Intune's Microsoft 365 Apps app installs Office through the Office CSP. One Office item, named as Intune
        // names the app, and the deployment ends Done, not "Waiting for the next item".
        static void OfficeDemo()
        {
            DemoScenario sc = Demo.Get("office");
            T.Eq("office", sc.Name, "office demo: chosen by name");
            T.Check(Demo.Get("autopilot").Name == "autopilot" && Demo.Get(null).Name == "autopilot", "office demo: the default demo is still Autopilot");
            Engine e = Engine.ForDemo("office", Now.AddSeconds(-sc.StartAt));
            e.SetExpected(sc.Expected);
            e.Apply(e.DemoTo(sc.StartAt));
            Session s = e.S;
            int office = 0, placeholders = 0;
            Item o = null;
            foreach (Item i in s.Items)
            {
                if (i.Expected) placeholders++;
                else if (i.Kind == Kinds.Office) { office++; o = i; }
            }
            T.Eq(1, office, "office demo: one Office item");
            T.Eq(0, placeholders, "office demo: no expected app left as a placeholder");
            T.Check(o != null && o.State == State.Succeeded && o.PhaseKey == Phases.DeviceSetup, "office demo: Office is done in Device setup");
            T.Eq("Microsoft 365 Apps for Windows 10", ExpectedApps.TitleOf(o), "office demo: the title is Intune's name");
            State all = WatchHead.Overall(s, false);
            T.Eq(State.Succeeded, all, "office demo: the deployment is Done");
            T.Check(WatchHead.Title(s, all) != "Waiting for the next item", "office demo: no Waiting for the next item");
            T.Eq(State.Succeeded, WatchHead.StripState(s), "office demo: compact says Done too");
            foreach (Finding f in s.Findings) T.Check(f.Kind != FindingKinds.ExpectedMissing, "office demo: nothing is missing: " + f.Title);
        }

        sealed class Source : IOverviewSource
        {
            public string Name;
            public List<RemoteDeployment> Rows = new List<RemoteDeployment>();
            public string Customer { get { return Name; } }
            public string Kind { get { return OverviewKinds.Agents; } }
            public int RefreshSeconds { get { return 60; } }
            public IRemoteCatalog Catalog { get { return null; } }
            public List<RemoteDeployment> List(DateTime sinceUtc) { return new List<RemoteDeployment>(Rows); }
            public Session Load(RemoteDeployment d) { return null; }
        }

        static RemoteDeployment Dep(string device, DateTime last)
        {
            RemoteDeployment d = new RemoteDeployment();
            d.Key = "sessions/" + device.ToLowerInvariant() + ".json.gz";
            d.Device = device;
            d.State = State.Succeeded;
            d.LastUtc = last;
            d.StartUtc = last.AddMinutes(-30);
            return d;
        }

        // Reports and the customer counts beyond 7 days read the range lists: a hidden device is left out there too, also
        // when it was hidden after the list was read.
        static void ReportsHidden()
        {
            Source contoso = new Source();
            contoso.Name = "Contoso";
            contoso.Rows.Add(Dep("CONTOSO-1", Now.AddDays(-20)));
            contoso.Rows.Add(Dep("CONTOSO-10", Now.AddDays(-25)));
            List<IOverviewSource> src = new List<IOverviewSource>();
            src.Add(contoso);
            HiddenDevices h = new HiddenDevices(null);
            RangeListCache lists = new RangeListCache();
            lists.Hidden = h;
            T.Eq(2, lists.Read(src, TimeRange.Month, Now, false).Rows.Count, "reports: both devices before hiding");
            h.Hide("Contoso", new string[] { "CONTOSO-1" });
            RangeListCache.Result r = lists.Read(src, TimeRange.Month, Now.AddSeconds(5), false);
            T.Eq(1, r.Reused, "reports: the list is reused");
            T.Eq(1, r.Rows.Count, "reports: the hidden device is left out of reused rows");
            T.Eq("CONTOSO-10", r.Rows[0].D.Device, "reports: CONTOSO-10 is not CONTOSO-1");
            T.Eq(1, lists.Rows(TimeRange.Month).Count, "reports: Rows leaves it out too");
            T.Eq(1, lists.Read(src, TimeRange.Month, Now.AddMinutes(5), true).Rows.Count, "reports: and a new read");
            h.Show("Contoso", new string[] { "CONTOSO-1" });
            T.Eq(2, lists.Rows(TimeRange.Month).Count, "reports: Show again brings it back");
            lists.Hidden = null;
            T.Eq(2, lists.Rows(TimeRange.Month).Count, "reports: no list hides nothing");
        }

        // The demo of Check my setup shows a customer with its own storage account, as Set up a customer makes it.
        static void CheckDemoStorage()
        {
            string t = System.IO.File.ReadAllText(Src("Ui.SetupCheck.cs"));
            T.Check(t.Contains("c.AgentLocation = OnCustomerStorage(r.Viewer);"), "check demo: the viewer link is on the customer's account");
            T.Check(t.Contains("r.Code.Upload = OnCustomerStorage(r.Code.Upload);") && t.Contains("r.Code.Agent = OnCustomerStorage(r.Code.Agent);"), "check demo: the customer code too");
            Customer c = new Customer();
            c.Name = "Contoso";
            c.AgentLocation = "https://" + "stcontosotv01" + ".blob.core.windows.net/trackvice?sv=1&sp=rl&sig=x";
            T.Eq(SetupCheck.PlaceAzure, SetupCheck.PlaceOf(c, false), "check demo: the place is customer storage");
        }
    }
}
