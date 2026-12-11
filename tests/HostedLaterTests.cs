namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    // Hosted storage is coming later for new setups (Features.HostedStorageForNew): shown greyed out where a new setup
    // would choose it, while a PC that has it set up keeps all of it. One switch turns it on again.
    public static class HostedLaterTests
    {
        public static void Run()
        {
            T.Check(!Features.HostedStorageForNew, "hosted later: the switch is off");
            Switch();
            CardText();
            NewSetup();
            InProgress();
            Existing();
            EveryNewSetup();
            EntryPoints();
            UiSources();
            bool was = Features.HostedStorageForNew;
            try
            {
                Features.HostedStorageForNew = true;
                SwitchedOn();
            }
            finally { Features.HostedStorageForNew = was; }
        }

        sealed class Plain : ICustomerProtector
        {
            public string Protect(string plain) { return plain; }
            public string Unprotect(string stored) { return stored; }
        }

        static SetupWizardRun NewRun(MemorySecrets secrets)
        {
            return new SetupWizardRun(new SetupWizardState(), new DemoWizardWeb(), secrets, new MemoryKeyStore(), new CustomerBook(new MemoryCustomerStorage(), new Plain()));
        }

        static OwnStorage Hosted()
        {
            AzureAccount a = new AzureAccount();
            a.Name = "contosoagents";
            a.BlobEndpoint = "https://contosoagents.blob.core.windows.net/";
            a.Location = "westeurope";
            a.Id = Arm.AccountId("2f6c1e8a-4b3d-4e5f-9a7c-1d2e3f4a5b6c", "rg-trackvice", "contosoagents");
            return OwnStorage.Make(a, Convert.ToBase64String(new byte[64]), "2f6c1e8a-4b3d-4e5f-9a7c-1d2e3f4a5b6c", DateTime.UtcNow);
        }

        static bool Throws(Action a)
        {
            try { a(); return false; }
            catch (SetupException) { return true; }
        }

        static void Switch()
        {
            T.Check(!Features.HostedOffered(false), "hosted later: not offered on a PC without it");
            T.Check(Features.HostedOffered(true), "hosted later: offered on a PC that has it set up");
            T.Eq("Coming later", Features.ComingLater, "hosted later: the label");
        }

        static void CardText()
        {
            string[] later = SetupWords.PlaceCard(SetupWizard.PlaceYours, false, false), laterOwn = SetupWords.PlaceCard(SetupWizard.PlaceYours, true, false);
            T.Eq("Hosted storage", later[0], "hosted later: the card keeps its title");
            T.Eq("One storage account in your Azure that holds all your customers. Not available yet.", later[1], "hosted later: the card says it is not available");
            T.Eq(later[1], laterOwn[1], "hosted later: the same for your own organization");
            T.Eq(SetupWords.HostedText, SetupWords.PlaceCard(SetupWizard.PlaceYours, false, true)[1], "hosted later: offered, the text of before");
            T.Eq(SetupWords.CustomerStorage, SetupWords.PlaceCard(SetupWizard.PlaceCustomer, false, false)[0], "hosted later: customer storage is not changed");
        }

        // A PC without Hosted storage: customer storage is chosen, and Hosted storage cannot be.
        static void NewSetup()
        {
            SetupWizardRun run = NewRun(new MemorySecrets());
            T.Check(!run.HostedOffered, "new setup: Hosted storage is not offered");
            run.Choose(SetupDestinations.Azure);
            T.Eq(SetupWizard.PlaceCustomer, run.State.Place, "new setup: customer storage is chosen");
            T.Check(Throws(delegate { run.ChoosePlace(SetupWizard.PlaceYours); }), "new setup: Hosted storage cannot be chosen");
            T.Eq(SetupWizard.PlaceCustomer, run.State.Place, "new setup: and customer storage stays chosen");
            T.Check(SetupWizard.InCustomerAzure(run.State), "new setup: the data goes to the customer's Azure");
            T.Check(Throws(delegate { run.RunStorage(null, null, new byte[0], "2.7.2"); }), "new setup: Hosted storage is not set up");
            T.Eq(SetupWizard.PlaceCustomer, run.State.Place, "new setup: and the place is not changed by it");
            T.Check(!run.State.StorageDone, "new setup: nothing is done");
            T.Check(run.SettleHostedPlace() == null, "new setup: nothing to switch");
        }

        static SetupWizardState Kept(string place, bool storageDone, bool customerDone)
        {
            SetupWizardState s = new SetupWizardState();
            s.Destination = SetupDestinations.Azure;
            s.Place = place;
            s.Step = customerDone ? SetupWizard.Devices : SetupWizard.Customer;
            s.StorageDone = storageDone;
            s.CustomerDone = customerDone;
            s.Customer = "Northwind Traders";
            return s;
        }

        // A setup kept with Hosted storage on a PC that has none goes on with customer storage, with one line.
        static void InProgress()
        {
            SetupWizardState s = Kept(SetupWizard.PlaceYours, true, false);
            s.Note(SetupWizard.Storage, "Storage account contosoagents", "Set up on this PC already.", "", true);
            string line = SetupWizard.SettleHosted(s, false);
            T.Eq(SetupWizard.SwitchedToCustomer, line, "in progress: one line says so");
            T.Check(line.IndexOf('\n') < 0, "in progress: on one line");
            T.Eq(SetupWizard.PlaceCustomer, s.Place, "in progress: customer storage");
            T.Check(!s.StorageDone, "in progress: the Storage step is to do again");
            T.Check(SetupWizard.SettleHosted(s, false) == null, "in progress: only once");

            SetupWizardState old = SetupWizardState.Parse("{\"Destination\":\"azure\",\"Step\":\"storage\"}");
            T.Eq(SetupWizard.SwitchedToCustomer, SetupWizard.SettleHosted(old, false), "in progress: a 2.6.0 state with no place is switched too");
            T.Check(SetupWizard.InCustomerAzure(old), "in progress: and keeps its data in the customer's Azure");
            T.Eq("storage", SetupWizard.Resume(old, new SetupWizard.Facts { IntuneSignedIn = true, StorageSaved = false }), "in progress: it resumes at Storage");

            SetupWizardState kept = Kept(SetupWizard.PlaceYours, true, true);
            T.Check(SetupWizard.SettleHosted(kept, false) == null && kept.Place == SetupWizard.PlaceYours && kept.StorageDone, "in progress: a customer added already is left as it was made");
            SetupWizardState add = Kept(SetupWizard.PlaceYours, true, false);
            add.AddOnly = true;
            T.Check(SetupWizard.SettleHosted(add, false) == null && add.Place == SetupWizard.PlaceYours, "in progress: adding a way to a customer is left as it is");
            SetupWizardState mine = Kept(SetupWizard.PlaceYours, true, false);
            T.Check(SetupWizard.SettleHosted(mine, true) == null && mine.Place == SetupWizard.PlaceYours && mine.StorageDone, "in progress: with Hosted storage on this PC the setup goes on as it began");
            SetupWizardState share = new SetupWizardState();
            share.Destination = SetupDestinations.Share;
            T.Check(SetupWizard.SettleHosted(share, false) == null && share.Place == "", "in progress: a share has no place to switch");

            // Through the run, as the window does when it opens.
            SetupWizardRun r = new SetupWizardRun(Kept(SetupWizard.PlaceYours, true, false), new DemoWizardWeb(), new MemorySecrets(), new MemoryKeyStore(), new CustomerBook(new MemoryCustomerStorage(), new Plain()));
            T.Eq(SetupWizard.SwitchedToCustomer, r.SettleHostedPlace(), "in progress: the run switches a kept setup");
            T.Check(SetupWizard.InCustomerAzure(r.State), "in progress: the run's state is customer storage");
        }

        // A PC with Hosted storage set up keeps all of it.
        static void Existing()
        {
            MemorySecrets sec = new MemorySecrets();
            Hosted().Save(sec);
            SetupWizardRun run = NewRun(sec);
            T.Check(run.HostedOffered, "existing: Hosted storage is offered on a PC that has it");
            run.Choose(SetupDestinations.Azure);
            T.Eq(SetupWizard.PlaceCustomer, run.State.Place, "existing: customer storage is still the default");
            run.ChoosePlace(SetupWizard.PlaceYours);
            T.Eq(SetupWizard.PlaceYours, run.State.Place, "existing: Hosted storage can be chosen");
            run.RunStorage(null, null, new byte[0], "2.7.2");
            T.Check(run.State.StorageDone, "existing: the Hosted storage on this PC is used");
            T.Check(run.SettleHostedPlace() == null && run.State.Place == SetupWizard.PlaceYours, "existing: the setup is not switched");
            // Set up storage again forgets it first: the run still offers Hosted storage.
            OwnStorage.Forget(sec);
            T.Check(run.HostedOffered, "existing: forgotten for Set up storage again, still offered in this run");
            SetupWizardRun kept = new SetupWizardRun(Kept(SetupWizard.PlaceYours, true, false), new DemoWizardWeb(), WithHosted(), new MemoryKeyStore(), new CustomerBook(new MemoryCustomerStorage(), new Plain()));
            T.Check(kept.SettleHostedPlace() == null && kept.State.Place == SetupWizard.PlaceYours, "existing: a setup in progress with Hosted storage goes on");

            foreach (DeviceMenuEntry e in DeviceMenu.ForCustomers("Contoso", true)) T.Check(!e.Later, "existing: nothing greyed out in the Customers menu: " + e.Id);
            GetStartedState g = new GetStartedState();
            g.StorageSet = g.PublishedKnown = true;
            List<GetStartedStep> l = GetStarted.Steps(g);
            T.Eq("Open Hosted storage", l[0].Button, "existing: Get started opens Hosted storage");
            T.Check(l[0].Text.Contains("Or Hosted storage") && !l[0].Text.Contains(Features.HostedLater), "existing: Get started explains Hosted storage");
            T.Check(l[1].Text.Contains("Hosted storage"), "existing: Publish names Hosted storage");
            T.Check(GettingStarted.Steps(GettingStarted.Customers, new FixedSetupFacts(true, false, false, false), Features.HostedOffered(true))[0].Text.Contains("Or Hosted storage"), "existing: the welcome checklist explains Hosted storage");
            T.Eq(0, OverviewModel.SetupNeeds(true, true, true, DeviceSides.Both).Count, "existing: Overview asks for nothing");
            T.Eq(1, OverviewModel.SetupNeeds(true, false, false, DeviceSides.Both).Count, "existing: Overview asks only for the customer");
            foreach (string id in SettingsCatalog.HostedOnly) T.Check(SettingsCatalog.Find(id) != null, "existing: the setting is still there: " + id);
        }

        // Hosted storage set up on this PC, even with every customer removed: each new setup starts with customer
        // storage. Hosted storage only when it is picked in that setup; a setup in progress keeps what it chose.
        static void EveryNewSetup()
        {
            Func<string, bool> none = delegate (string n) { return false; };
            Func<string, bool> all = delegate (string n) { return true; };

            SetupWizardState removed = Kept(SetupWizard.PlaceYours, true, true);
            SetupWizardState fresh = SetupWizard.Opening(removed, none);
            T.Check(!fresh.HasStarted && fresh.Place == "", "every new setup: a setup whose customer was removed is over");
            SetupWizardRun run = new SetupWizardRun(fresh, new DemoWizardWeb(), WithHosted(), new MemoryKeyStore(), new CustomerBook(new MemoryCustomerStorage(), new Plain()));
            T.Check(run.HostedOffered, "every new setup: Hosted storage is still offered");
            run.Choose(SetupDestinations.Azure);
            T.Eq(SetupWizard.PlaceCustomer, run.State.Place, "every new setup: customer storage is chosen, not the last choice");
            T.Check(run.SettleHostedPlace() == null && SetupWizard.InCustomerAzure(run.State), "every new setup: and stays chosen");
            run.ChoosePlace(SetupWizard.PlaceYours);
            T.Eq(SetupWizard.PlaceYours, run.State.Place, "every new setup: Hosted storage when picked in this setup");

            // Through the text it is kept as, as when the window opens again.
            SetupWizardState parsed = SetupWizard.Opening(SetupWizardState.Parse(removed.Text()), none);
            T.Check(!parsed.HasStarted, "every new setup: also from the kept text");

            SetupWizardState listed = Kept(SetupWizard.PlaceYours, true, true);
            T.Check(SetupWizard.Opening(listed, all) == listed && listed.Place == SetupWizard.PlaceYours, "every new setup: a setup waiting for its first device keeps Hosted storage");
            SetupWizardState going = Kept(SetupWizard.PlaceYours, true, false);
            T.Check(SetupWizard.Opening(going, none) == going && going.Place == SetupWizard.PlaceYours && going.StorageDone, "every new setup: a saved setup in progress keeps its choice");
            SetupWizardState theirs = Kept(SetupWizard.PlaceCustomer, false, false);
            T.Check(SetupWizard.Opening(theirs, none).Place == SetupWizard.PlaceCustomer, "every new setup: customer storage in progress stays");

            SetupWizardState done = Kept(SetupWizard.PlaceYours, true, true);
            done.Way = SetupWays.Intune;
            done.FirstDeviceSeen = true;
            T.Check(!SetupWizard.Opening(done, all).HasStarted, "every new setup: a finished setup is not shown again");

            SetupWizardState old = SetupWizardState.Parse("{\"Destination\":\"azure\",\"Step\":\"storage\"}");
            T.Eq(SetupWizard.PlaceCustomer, SetupWizard.Opening(old, none).Place, "every new setup: a 2.6.0 state that made nothing gets customer storage");
            SetupWizardState oldMade = SetupWizardState.Parse("{\"Destination\":\"azure\",\"Step\":\"customer\",\"StorageDone\":true}");
            T.Eq("", SetupWizard.Opening(oldMade, none).Place, "every new setup: a 2.6.0 state with Hosted storage set up keeps it");
            SetupWizardState add = Kept(SetupWizard.PlaceYours, true, true);
            add.AddOnly = true;
            T.Check(SetupWizard.Opening(add, none) == add, "every new setup: adding a way is left to Resume");
            T.Check(!SetupWizard.Opening(null, none).HasStarted, "every new setup: nothing kept");

            // Set up another customer after a setup with Hosted storage.
            SetupWizardRun again = new SetupWizardRun(Kept(SetupWizard.PlaceYours, true, true), new DemoWizardWeb(), WithHosted(), new MemoryKeyStore(), new CustomerBook(new MemoryCustomerStorage(), new Plain()));
            again.StartOver();
            again.Choose(SetupDestinations.Azure);
            T.Eq(SetupWizard.PlaceCustomer, again.State.Place, "every new setup: another customer starts with customer storage");
            T.Check(!SetupWizard.AnotherHosted.Contains("used again"), "every new setup: the last page does not promise Hosted storage again");
        }

        static MemorySecrets WithHosted()
        {
            MemorySecrets s = new MemorySecrets();
            Hosted().Save(s);
            return s;
        }

        // Where a new Hosted storage would be set up: greyed out, or left out.
        static void EntryPoints()
        {
            List<DeviceMenuEntry> menu = DeviceMenu.ForCustomers("Contoso", false);
            foreach (DeviceMenuEntry e in menu)
            {
                if (e.Separator) continue;
                bool later = e.Id == DeviceMenu.YourStorage || e.Id == DeviceMenu.AddCustomer;
                T.Eq(later, e.Later, "entry points: Customers menu " + e.Id + (later ? " is greyed out" : " is not"));
            }
            bool defLater = false;
            foreach (DeviceMenuEntry e in DeviceMenu.ForCustomers(null)) if (e.Id == DeviceMenu.YourStorage) defLater = e.Later;
            T.Check(defLater, "entry points: the menu follows the switch by default");

            List<GetStartedStep> l = GetStarted.Steps(new GetStartedState());
            T.Check(l[0].Text.EndsWith(Features.HostedLater), "entry points: Get started says Hosted storage is coming later");
            foreach (string n in l[0].Needs) T.Check(!n.StartsWith("For Hosted storage"), "entry points: Get started asks nothing for Hosted storage");
            foreach (string n in l[1].Needs) T.Check(!n.StartsWith("For Hosted storage"), "entry points: Publish asks nothing for Hosted storage");
            T.Check(!l[1].Text.Contains("Hosted storage"), "entry points: Publish does not name Hosted storage");
            T.Eq("Set up a customer", l[0].Button, "entry points: the storage step opens Set up a customer");

            foreach (string audience in new string[] { GettingStarted.Customers, GettingStarted.Own })
            {
                string t = GettingStarted.Steps(audience, new FixedSetupFacts(false, false, false, false), false)[0].Text;
                T.Check(t.Contains(audience == GettingStarted.Own ? Features.HostedLaterOwn : Features.HostedLater) && !t.Contains("Settings > Hosted storage"), "entry points: the welcome checklist says coming later (" + audience + ")");
            }

            List<SetupNeed> needs = OverviewModel.SetupNeeds(false, false, false, DeviceSides.Both, false);
            foreach (SetupNeed n in needs) T.Check(n.ActionText != "Set up Hosted storage", "entry points: Overview offers no Hosted storage");

            T.Check(SettingsCatalog.IsHostedOnly("yourstorage") && SettingsCatalog.IsHostedOnly("removestorage"), "entry points: the palette leaves the Hosted storage rows out");
            T.Check(!SettingsCatalog.IsHostedOnly("agentupdate"), "entry points: Publish agent update stays, for customer storage and shares");
        }

        // The window parts, which the tests do not build: read from the sources.
        static void UiSources()
        {
            string card = File.ReadAllText(Path.Combine("src", "Ui.StorageSecurity.cs"));
            T.Check(card.Contains("if (Later) return;"), "ui: a greyed-out card cannot be chosen");
            T.Check(card.Contains("Enabled = !value;") && card.Contains("TabStop = !value;"), "ui: a greyed-out card takes no mouse, and Tab goes past it");
            T.Check(card.Contains("if (Later) { PaintLater(g); return; }"), "ui: a greyed-out card is drawn dimmed, without hover");
            string wizard = File.ReadAllText(Path.Combine("src", "Ui.SetupWizard.cs"));
            T.Check(wizard.Contains("if (!offered) yours.Later = true;"), "ui: the Hosted storage card is greyed out when not offered");
            T.Check(wizard.Contains("PlaceCard(SetupWizard.PlaceYours, ownOrg, offered)"), "ui: with its text");
            T.Check(wizard.Contains("run.SettleHostedPlace()"), "ui: a kept setup is switched when the window opens");
            T.Check(wizard.Contains("if (!run.HostedOffered) { Menus.Later(hosted); Menus.Later(add); }"), "ui: Advanced greys out Hosted storage and Add customer");
            string started = File.ReadAllText(Path.Combine("src", "Ui.GetStarted.cs"));
            T.Check(started.Contains("else l.Later = true;"), "ui: Get started greys out its Hosted storage line");
            string storage = File.ReadAllText(Path.Combine("src", "Ui.YourStorage.cs"));
            T.Check(storage.Contains("bSetUp.Enabled = !later;"), "ui: Settings greys out Set up");
            T.Check(storage.Contains("later = !isDemo && !again && !Features.HostedOffered(before != null);"), "ui: the Hosted storage window says coming later, but not for Set up storage again");
        }

        // The one switch turns everything back on.
        static void SwitchedOn()
        {
            T.Check(Features.HostedOffered(false), "switch on: offered on any PC");
            SetupWizardRun run = NewRun(new MemorySecrets());
            T.Check(run.HostedOffered, "switch on: the run offers Hosted storage");
            run.Choose(SetupDestinations.Azure);
            T.Eq(SetupWizard.PlaceCustomer, run.State.Place, "switch on: customer storage is still the default");
            run.ChoosePlace(SetupWizard.PlaceYours);
            T.Eq(SetupWizard.PlaceYours, run.State.Place, "switch on: Hosted storage can be chosen");
            T.Check(run.SettleHostedPlace() == null, "switch on: a kept setup is not switched");
            T.Check(Throws(delegate { run.RunStorage(null, null, new byte[0], "2.7.2"); }), "switch on: setting it up needs a sign-in, as before");
            foreach (DeviceMenuEntry e in DeviceMenu.ForCustomers("Contoso")) T.Check(!e.Later, "switch on: nothing greyed out: " + e.Id);
            List<GetStartedStep> l = GetStarted.Steps(new GetStartedState());
            T.Check(l[0].Text.Contains("Or Hosted storage") && !l[0].Text.Contains(Features.HostedLater), "switch on: Get started offers Hosted storage");
            bool needs = false;
            foreach (string n in l[0].Needs) if (n.StartsWith("For Hosted storage:")) needs = true;
            T.Check(needs, "switch on: and says what it needs");
            T.Check(GettingStarted.Steps(GettingStarted.Customers, new FixedSetupFacts(false, false, false, false))[0].Text.Contains("Or Hosted storage"), "switch on: the welcome checklist offers it");
            T.Eq(3, OverviewModel.SetupNeeds(false, false, false, DeviceSides.Both).Count, "switch on: Overview asks for Hosted storage again");
        }
    }
}
