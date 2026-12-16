namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.0.1 package C, Overview: the setup card, the empty Now title, a source that could not be read, a device that waits for Intune.
    public static class V301OverviewTests
    {
        static Customer Made(string name, bool link, bool names, string tenant)
        {
            Customer c = new Customer();
            c.Name = name;
            if (link) c.AgentLocation = "https://contoso.blob.core.windows.net/trackvice?sp=rl&sig=AbCdEf";
            if (names) c.Names = new CustomerNames();
            if (tenant != null) c.Tenant = tenant;
            return c;
        }

        static bool Has(List<SetupNeed> l, string id)
        {
            foreach (SetupNeed n in l) if (n.Id == id) return true;
            return false;
        }

        public static void Run()
        {
            SetupFactsCustomerStorage();
            SetupFactsOtherWays();
            OverviewEmptyTitle();
            ProblemLine();
            FailedSourceKeepsLastList();
            FailedSourceAfterRestart();
            WaitingDeviceCounts();
            AttentionNotRead();
        }

        static readonly DateTime Now = new DateTime(2026, 12, 16, 9, 30, 0, DateTimeKind.Utc);

        sealed class FakeSource : IOverviewSource
        {
            readonly string customer, kind;
            public FakeSource(string customer, string kind) { this.customer = customer; this.kind = kind; }
            public string Customer { get { return customer; } }
            public string Kind { get { return kind; } }
            public int RefreshSeconds { get { return 60; } }
            public IRemoteCatalog Catalog { get { return null; } }
            public List<RemoteDeployment> Rows = new List<RemoteDeployment>();
            public Exception Fail;
            public List<RemoteDeployment> List(DateTime sinceUtc)
            {
                if (Fail != null) throw Fail;
                return new List<RemoteDeployment>(Rows);
            }
            public Session Load(RemoteDeployment d) { Session s = new Session(); s.Computer = d.Device; return s; }
        }

        static RemoteDeployment Row(string device, DateTime last, State st)
        {
            RemoteDeployment d = new RemoteDeployment();
            d.Key = "sessions/" + device.ToLowerInvariant() + ".json.gz";
            d.Device = device;
            d.LastUtc = last;
            d.StartUtc = last.AddHours(-1);
            d.State = st;
            d.StateText = st == State.Installing ? "Installing" : "Done";
            d.Serial = "SN-0417";
            return d;
        }

        static SourceProblem Prob(string customer, string kind, string reason)
        {
            SourceProblem p = new SourceProblem();
            p.Customer = customer;
            p.Kind = kind;
            p.Reason = reason;
            return p;
        }

        static void ProblemLine()
        {
            List<SourceProblem> one = new List<SourceProblem>();
            SourceProblem p = Prob("Contoso", OverviewKinds.Agents, "The viewer link has expired.");
            p.Hint = "Edit the customer to renew the viewer link.";
            one.Add(p);
            string line = OverviewModel.ProblemLine(one);
            T.Eq("Contoso (devices with the agent) could not be read: the viewer link has expired. Edit the customer to renew the viewer link.", line, "v301 problem: one source, with its reason and what to do");
            List<SourceProblem> two = new List<SourceProblem>();
            two.Add(Prob("Contoso", OverviewKinds.Agents, "The viewer link has expired."));
            two.Add(Prob("Fabrikam", OverviewKinds.Sccm, "RPC server is unavailable."));
            T.Eq("2 could not be read: Contoso (agent devices), Fabrikam (SCCM).", OverviewModel.ProblemLine(two), "v301 problem: two sources are named");
            // Devices and older deployments of one source are one source.
            List<SourceProblem> same = new List<SourceProblem>();
            same.Add(Prob("Contoso", OverviewKinds.Agents, "Denied."));
            SourceProblem older = Prob("Contoso", OverviewKinds.Agents, "Denied.");
            older.Older = true;
            same.Add(older);
            T.Check(OverviewModel.ProblemLine(same).StartsWith("Contoso (devices with the agent) could not be read", StringComparison.Ordinal), "v301 problem: one source is counted once");
            T.Eq("", OverviewModel.ProblemLine(new List<SourceProblem>()), "v301 problem: nothing, no line");
            SourceProblem kept = Prob("Contoso", OverviewKinds.Agents, "The viewer link has expired.");
            kept.AsOfUtc = new DateTime(2026, 12, 16, 8, 12, 0, DateTimeKind.Utc);
            string kl = OverviewModel.ProblemLine(new List<SourceProblem>(new SourceProblem[] { kept }));
            T.Check(kl.StartsWith("Contoso: shown as read at " + kept.AsOfUtc.Value.ToLocalTime().ToString("HH:mm") + "; the newest read failed: the viewer link has expired.", StringComparison.Ordinal), "v301 problem: a kept list says when it was read: " + kl);
            T.Eq("Edit the customer to renew the viewer link.", OverviewModel.HintFor("The viewer link has expired."), "v301 problem: hint for an expired link");
            T.Eq(null, OverviewModel.HintFor("The disk is full."), "v301 problem: no hint for the rest");
        }

        static OverviewSnapshot ReadTwo(out FakeSource bad, out OverviewLoader loader, string cacheFolder)
        {
            bad = new FakeSource("Contoso", OverviewKinds.Agents);
            bad.Rows.Add(Row("CONTOSO-PC01", Now.AddMinutes(-20), State.Installing));
            FakeSource good = new FakeSource("Fabrikam", OverviewKinds.Agents);
            good.Rows.Add(Row("FAB-PC01", Now.AddMinutes(-30), State.Succeeded));
            loader = new OverviewLoader(new IOverviewSource[] { bad, good });
            if (cacheFolder != null) loader.Cache = new OverviewListCache(cacheFolder);
            return loader.Read(Now, false);
        }

        static string TempFolder()
        {
            return System.IO.Path.Combine(System.IO.Path.GetTempPath(), "tv-v301-ovl-" + Guid.NewGuid().ToString("N"));
        }

        static void FailedSourceKeepsLastList()
        {
            string folder = TempFolder();
            try
            {
                FakeSource bad;
                OverviewLoader loader;
                OverviewSnapshot s1 = ReadTwo(out bad, out loader, folder);
                T.Eq(0, s1.Failed.Count, "v301 last list: a good read has no problem");
                bad.Fail = new StoreException("The viewer link has expired.");
                OverviewSnapshot s2 = loader.Read(Now.AddMinutes(5), false);
                T.Eq(1, s2.Failed.Count, "v301 last list: the failed source is one problem");
                T.Eq("Contoso", s2.Failed[0].Customer, "v301 last list: which source");
                T.Check(s2.Failed[0].Reason.Contains("expired"), "v301 last list: why");
                T.Check(s2.Failed[0].AsOfUtc.HasValue && s2.Failed[0].AsOfUtc.Value == Now, "v301 last list: the problem says which read is shown");
                OverviewData d = OverviewModel.Build(s2, new OverviewFilter(), Now.AddMinutes(5), Now.AddHours(-9), null);
                T.Eq(1, d.Now.Count, "v301 last list: the device of the failed source is still in Now");
                T.Check(d.Now[0].AsOfUtc.HasValue, "v301 last list: it is marked as read at");
                T.Check(OverviewModel.AsReadText(d.Now[0].AsOfUtc).StartsWith("as read ", StringComparison.Ordinal), "v301 last list: the words");
                T.Eq(1, d.Week.Finished, "v301 last list: the other source's finished device counts");
                foreach (string f in System.IO.Directory.GetFiles(folder))
                {
                    string text = System.IO.File.ReadAllText(f);
                    T.Check(!text.Contains("sig=") && !text.Contains("sessions/") && !text.Contains("blob.core"), "v301 last list: the file on disk has no link, key or upload name");
                }
            }
            finally { try { System.IO.Directory.Delete(folder, true); } catch (Exception) { } }
        }

        static void FailedSourceAfterRestart()
        {
            string folder = TempFolder();
            try
            {
                FakeSource bad;
                OverviewLoader loader;
                ReadTwo(out bad, out loader, folder);
                // A new app start: nothing in memory, the source cannot be read.
                FakeSource bad2 = new FakeSource("Contoso", OverviewKinds.Agents);
                bad2.Fail = new StoreException("The viewer link has expired.");
                OverviewLoader again = new OverviewLoader(new IOverviewSource[] { bad2 });
                again.Cache = new OverviewListCache(folder);
                OverviewSnapshot s = again.Read(Now.AddHours(2), false);
                T.Eq(1, s.Devices.Count, "v301 restart: the device is there from the file");
                T.Eq("CONTOSO-PC01", s.Devices[0].D.Device, "v301 restart: the same device");
                T.Check(s.Devices[0].AsOfUtc.HasValue && s.Devices[0].AsOfUtc.Value == Now, "v301 restart: as read at the time of the good read");
                OverviewData d = OverviewModel.Build(s, new OverviewFilter(), Now.AddHours(2), Now.AddHours(-9), null);
                T.Eq(1, d.Now.Count, "v301 restart: counted in Now");
                // Without a file nothing is shown, as before.
                OverviewLoader plain = new OverviewLoader(new IOverviewSource[] { bad2 });
                T.Eq(0, plain.Read(Now.AddHours(2), false).Devices.Count, "v301 restart: no file, no devices");
                // A list older than a week is not used.
                OverviewLoader late = new OverviewLoader(new IOverviewSource[] { bad2 });
                late.Cache = new OverviewListCache(folder);
                T.Eq(0, late.Read(Now.AddDays(8), false).Devices.Count, "v301 restart: a list older than seven days is not used");
                // A cut file is no list.
                foreach (string f in System.IO.Directory.GetFiles(folder)) System.IO.File.WriteAllText(f, "{\"Kind\":\"TrackVice overview li");
                OverviewLoader broken = new OverviewLoader(new IOverviewSource[] { bad2 });
                broken.Cache = new OverviewListCache(folder);
                T.Eq(0, broken.Read(Now.AddHours(2), false).Devices.Count, "v301 restart: a broken file is no list");
            }
            finally { try { System.IO.Directory.Delete(folder, true); } catch (Exception) { } }
        }

        // A device whose only open item is a Microsoft 365 Apps item with a waiting verdict.
        static OverviewDevice Waiter(string phaseKey, string code)
        {
            Session s = new Session();
            s.Computer = "CONTOSO-PC01";
            Item done = new Item();
            done.Key = "app:1";
            done.Name = "Contoso VPN";
            done.State = State.Succeeded;
            done.PhaseKey = phaseKey;
            s.Items.Add(done);
            Item office = new Item();
            office.Key = "office:1";
            office.Name = "Microsoft 365 Apps";
            office.State = State.Pending;
            office.PhaseKey = phaseKey;
            office.Verdict = new Verdict();
            office.Verdict.Code = code;
            office.Verdict.State = State.Pending;
            s.Items.Add(office);
            OverviewDevice o = new OverviewDevice();
            o.Customer = "Contoso";
            o.Kind = OverviewKinds.Agents;
            o.S = s;
            o.D = Row("CONTOSO-PC01", Now.AddMinutes(-2), State.Pending);
            return o;
        }

        static void WaitingDeviceCounts()
        {
            OverviewDevice o = Waiter(Phases.DeviceSetup, VerdictCodes.InstalledWaiting);
            T.Check(o.Waiting, "v301 waiting: a device that only waits for Intune");
            T.Eq("Microsoft 365 Apps", o.WaitsForIntune, "v301 waiting: what it waits for");
            T.Check(o.Running(Now), "v301 waiting: in Now while its ESP phase has not ended");
            T.Check(!o.Finished(Now), "v301 waiting: not finished then");
            OverviewSnapshot snap = new OverviewSnapshot();
            snap.ReadUtc = Now;
            snap.Agents = true;
            snap.Devices.Add(o);
            OverviewData d = OverviewModel.Build(snap, new OverviewFilter(), Now, Now.AddHours(-9), null);
            T.Eq(1, d.Now.Count, "v301 waiting: one in Now");
            T.Eq("Waiting for Intune: Microsoft 365 Apps", d.Now[0].WaitsFor, "v301 waiting: the right side says what it waits for");
            T.Check(!d.Now[0].Failed, "v301 waiting: not failed");
            // The ESP ended: the user has signed in after Continue anyway.
            OverviewDevice ended = Waiter(Phases.DeviceSetup, VerdictCodes.CspRetrying);
            Item cont = new Item();
            cont.Key = "esp:continued";
            cont.Name = "Continue anyway";
            cont.State = State.Succeeded;
            cont.PhaseKey = Phases.DeviceSetup;
            ended.S.Items.Add(cont);
            Phase acc = new Phase();
            acc.Key = Phases.AccountSetup;
            acc.Name = "Account setup";
            ended.S.Phases.Add(acc);
            Item acct = new Item();
            acct.Key = "esp:acct1";
            acct.Name = "Account step";
            acct.State = State.Succeeded;
            acct.PhaseKey = Phases.AccountSetup;
            acct.EndUtc = Now.AddHours(-1);
            ended.S.Items.Add(acct);
            ended.S.SetInfo(EspSteps.AccountDoneInfo, EspSteps.AccountDoneText);
            ended.S.Rebuild();
            T.Check(!ended.Running(Now) && ended.Finished(Now), "v301 waiting: finished after the ESP ended");
            snap = new OverviewSnapshot();
            snap.ReadUtc = Now;
            snap.Agents = true;
            snap.Devices.Add(ended);
            d = OverviewModel.Build(snap, new OverviewFilter(), Now, Now.AddHours(-9), null);
            T.Eq(0, d.Now.Count, "v301 waiting: not in Now after the ESP");
            T.Eq(1, d.Today.Finished, "v301 waiting: counted as finished");
            T.Eq(1, d.Today.Succeeded, "v301 waiting: as a success");
            T.Eq(0, d.Today.Failed, "v301 waiting: not as a failure");
            // Outside an ESP phase: finished at once.
            OverviewDevice desk = Waiter(Phases.IntuneApps, VerdictCodes.InstalledWaiting);
            T.Check(!desk.Running(Now) && desk.Finished(Now), "v301 waiting: an item outside the ESP does not keep it in Now");
            // Another open item: not only waiting.
            OverviewDevice busy = Waiter(Phases.DeviceSetup, VerdictCodes.InstalledWaiting);
            busy.S.Items[0].State = State.Installing;
            T.Check(!busy.Waiting, "v301 waiting: an app that installs is not only waiting");
            // No verdict (an older agent): as before.
            OverviewDevice old = Waiter(Phases.DeviceSetup, VerdictCodes.InstalledWaiting);
            old.S.Items[1].Verdict = null;
            old.S.Items[1].State = State.Installing;
            T.Check(!old.Waiting && old.Running(Now), "v301 waiting: no verdict, still running");
        }

        static void AttentionNotRead()
        {
            FakeSource bad = new FakeSource("Contoso", OverviewKinds.Agents);
            bad.Fail = new StoreException("The viewer link has expired.");
            FakeSource good = new FakeSource("Fabrikam", OverviewKinds.Agents);
            OverviewSnapshot s = new OverviewLoader(new IOverviewSource[] { bad, good }).Read(Now, false);
            OverviewData d = OverviewModel.Build(s, new OverviewFilter(), Now, Now.AddHours(-9), null);
            int tiles = 0;
            foreach (AttentionTile t in d.Attention) if (t.Title == "Not read: Contoso") { tiles++; T.Eq(1, t.Level, "v301 not read: a warning"); T.Check(t.Text.Contains("expired"), "v301 not read: the reason"); }
            T.Eq(1, tiles, "v301 not read: one tile for the source");
            int level;
            T.Eq(1, OverviewRange.AttentionCount(d, out level), "v301 not read: counted once in the head line");
            OverviewFilter other = new OverviewFilter();
            other.Customer = "Fabrikam";
            T.Eq(0, OverviewRange.AttentionCount(OverviewModel.Build(s, other, Now, Now.AddHours(-9), null), out level), "v301 not read: another customer's view has no such tile");
        }

        static void SetupFactsCustomerStorage()
        {
            // Made with Set up a customer, code kept, no viewer link on this PC.
            List<Customer> book = new List<Customer>();
            book.Add(Made("Contoso", false, true, null));
            SetupFacts f = SetupFacts.Of(book, delegate (string who) { return who == "Contoso"; });
            T.Check(f.HasCustomer, "v301 setup: a customer from Set up a customer counts");
            T.Eq(1, f.UnreadableCustomers.Count, "v301 setup: it has no viewer link");
            T.Eq("Contoso", f.UnreadableCustomers[0], "v301 setup: the name");
            T.Eq(0, f.ReadableCustomers.Count, "v301 setup: none readable");
            SideFacts sf = new SideFacts();
            sf.Customers = f.HasCustomer;
            sf.Unreadable = f.UnreadableCustomers.ToArray();
            List<SetupNeed> needs = OverviewModel.SetupNeeds(sf, DeviceSides.Both);
            T.Check(!Has(needs, OverviewModel.Customer), "v301 setup: no A first customer");
            T.Check(Has(needs, OverviewModel.ViewerLink), "v301 setup: a viewer link is needed");
            int n = 0;
            foreach (SetupNeed x in needs) if (x.Id == OverviewModel.ViewerLink) { n++; T.Check(x.Title.StartsWith("Contoso has no viewer link", StringComparison.Ordinal) && x.ActionText == "Edit customer", "v301 setup: the card names the customer: " + x.Title); }
            T.Eq(1, n, "v301 setup: one viewer-link need");

            // Only the code kept, without names (a vault or import copy): the same.
            book[0] = Made("Contoso", false, false, null);
            f = SetupFacts.Of(book, delegate (string x) { return true; });
            T.Check(f.HasCustomer && f.UnreadableCustomers.Count == 1, "v301 setup: a kept code is enough");

            // With the link: nothing is missing.
            book[0] = Made("Contoso", true, true, null);
            f = SetupFacts.Of(book, delegate (string x) { return true; });
            sf = new SideFacts();
            sf.Customers = f.HasCustomer;
            sf.Unreadable = f.UnreadableCustomers.ToArray();
            T.Eq(1, f.ReadableCustomers.Count, "v301 setup: readable with a link");
            needs = OverviewModel.SetupNeeds(sf, DeviceSides.Intune);
            T.Check(!Has(needs, OverviewModel.Customer) && !Has(needs, OverviewModel.ViewerLink), "v301 setup: a customer with a link needs nothing");

            // An empty book asks for a first customer.
            f = SetupFacts.Of(new List<Customer>(), delegate (string x) { return false; });
            T.Check(!f.HasCustomer, "v301 setup: nobody in an empty book");
            needs = OverviewModel.SetupNeeds(new SideFacts(), DeviceSides.Intune);
            T.Check(Has(needs, OverviewModel.Customer) && !Has(needs, OverviewModel.ViewerLink), "v301 setup: an empty book asks for A first customer");

            // Two customers without a link.
            sf = new SideFacts();
            sf.Customers = true;
            sf.Unreadable = new string[] { "Contoso", "Fabrikam" };
            needs = OverviewModel.SetupNeeds(sf, DeviceSides.Both);
            bool two = false;
            foreach (SetupNeed x in needs) if (x.Id == OverviewModel.ViewerLink && x.Title.StartsWith("2 customers", StringComparison.Ordinal) && x.Text.Contains("Fabrikam")) two = true;
            T.Check(two, "v301 setup: two customers are one need");
        }

        static void SetupFactsOtherWays()
        {
            List<Customer> book = new List<Customer>();
            book.Add(Made("Fabrikam", false, false, "fabrikam.onmicrosoft.com"));
            SetupFacts f = SetupFacts.Of(book, delegate (string x) { return false; });
            T.Check(f.HasCustomer, "v301 setup: a tenant counts as before");
            T.Eq(0, f.UnreadableCustomers.Count, "v301 setup: a tenant only is not a missing viewer link");
            f = SetupFacts.Of(null, null);
            T.Check(!f.HasCustomer, "v301 setup: no book");
            // A code lookup that throws is no code.
            book[0] = Made("Northwind", false, false, null);
            f = SetupFacts.Of(book, delegate (string x) { throw new InvalidOperationException("locked"); });
            T.Check(!f.HasCustomer, "v301 setup: a failing code lookup is no code");
        }

        static void OverviewEmptyTitle()
        {
            string title = OverviewModel.EmptyTitle(DeviceSides.Both, false, true, false, false, false, 1);
            T.Check(title != "Nothing set up yet", "v301 empty: a customer without a viewer link is not 'Nothing set up yet' (" + title + ")");
            T.Eq("No viewer link on this PC", title, "v301 empty: says what is missing");
            T.Eq("Nothing set up yet", OverviewModel.EmptyTitle(DeviceSides.Both, false, false, false, false, false, 0), "v301 empty: nothing set up");
            T.Eq("Not read yet", OverviewModel.EmptyTitle(DeviceSides.Both, false, true, false, true, false, 0), "v301 empty: sources, no read yet");
            T.Eq("Nothing deploys right now", OverviewModel.EmptyTitle(DeviceSides.Both, false, true, false, true, true, 0), "v301 empty: read");
            T.Eq("No SCCM site yet", OverviewModel.EmptyTitle(DeviceSides.Sccm, false, true, false, false, false, 0), "v301 empty: SCCM side without a site");
            T.Eq("No devices with the agent yet", OverviewModel.EmptyTitle(DeviceSides.Intune, false, false, false, false, false, 0), "v301 empty: Intune side with nothing");
        }
    }
}
