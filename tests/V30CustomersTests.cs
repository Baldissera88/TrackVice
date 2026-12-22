namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    // The Customers page of the new layout (package P4): the cards, and what the page may call.
    public static class V30CustomersTests
    {
        static readonly DateTime Now = new DateTime(2026, 12, 15, 10, 0, 0, DateTimeKind.Utc);

        public static void Run()
        {
            Texts();
            Storage();
            CardState();
            Priority();
            Agents();
            Keep();
            Devices();
            NoData();
            Order();
            Links();
            Actions();
            Source();
        }

        static Customer Cust(string name, string location, bool live, int keep)
        {
            Customer c = new Customer();
            c.Name = name;
            c.AgentLocation = location;
            c.KeepDays = keep;
            if (live) { c.Live = LiveViewConfig.New(name); c.Live.On = true; }
            return c;
        }

        static string Blob(string account)
        {
            return "https://" + account + ".blob.core.windows.net/trackvice?sv=2024-11-04&sp=rl&sig=made-up";
        }

        static OverviewDevice Dev(string customer, string name, string version, DateTime last)
        {
            OverviewDevice o = new OverviewDevice();
            o.Customer = customer;
            o.Kind = OverviewKinds.Agents;
            o.D = new RemoteDeployment();
            o.D.Device = name;
            o.D.Key = name;
            o.D.Version = version;
            o.D.LastUtc = last;
            o.D.State = State.Succeeded;
            return o;
        }

        // An older agent that runs now (uploaded 5 minutes ago) and has run for 8 hours without updating: AgentVersions.Behind.
        static OverviewDevice Behind(OverviewDevice o)
        {
            o.D.LastUtc = Now.AddMinutes(-5);
            o.D.StartUtc = Now.AddHours(-8);
            return o;
        }

        static UpdateLocation Place(string version, params string[] customers)
        {
            UpdateLocation p = new UpdateLocation();
            p.State = UpdateState.Published;
            p.Version = version;
            foreach (string c in customers) p.Customers.Add(c);
            return p;
        }

        static List<CustomerCard> Build(IList<Customer> cs, OverviewSnapshot snap, IDictionary<string, int> counts, TimeRange r,
            string published, IList<UpdateLocation> places, IDictionary<string, DateTime> ends)
        {
            return CustomerCards.Build(cs, snap, counts, r, published, places, ends, Now);
        }

        static CustomerCard Find(List<CustomerCard> l, string name)
        {
            foreach (CustomerCard c in l) if (c.Name == name) return c;
            return null;
        }

        static void Texts()
        {
            T.Eq("C", CustomerCards.InitialOf("contoso"), "initial is the first letter in capitals");
            T.Eq("?", CustomerCards.InitialOf(" "), "no name: a question mark");
            T.Eq("Devices, last 7 days", CustomerCards.DevicesLabel(TimeRange.Week), "devices label for 7 days");
            T.Eq("Devices, last 30 days", CustomerCards.DevicesLabel(TimeRange.Month), "devices label for 30 days");
            T.Eq("Devices, today", CustomerCards.DevicesLabel(TimeRange.Today), "devices label for today");
            T.Eq("Devices, last 7 days", CustomerCards.DevicesLabel(null), "no range: the default");
        }

        static void Storage()
        {
            T.Eq("Customer storage \u00b7 stcontosotv01", CustomerCards.StoreText(Cust("Contoso", Blob("stcontosotv01"), false, 0)), "customer storage names the account");
            T.Eq("Task sequence \u00b7 file share", CustomerCards.StoreText(Cust("Adatum", @"\\FS01\TrackVice$\Adatum", false, 0)), "a share is a task sequence share");
            Customer sccm = Cust("Woodgrove", "", false, 0);
            sccm.SccmServer = "CM01.woodgrove.test";
            T.Eq("SCCM \u00b7 CM01.woodgrove.test", CustomerCards.StoreText(sccm), "SCCM only: the server");
            // 3.1.5: a customer without storage is read from Intune.
            T.Eq("Read from Intune", CustomerCards.StoreText(Cust("Empty", "", false, 0)), "nothing set");
            T.Check(!CustomerCards.StoreText(Cust("Contoso", Blob("stcontosotv01"), false, 0)).Contains("sig="), "no token in the store text");
            T.Check(CustomerCards.IsShare(Cust("A", @"\\FS01\x", false, 0)) && !CustomerCards.IsShare(Cust("B", Blob("sta"), false, 0)) && !CustomerCards.IsShare(Cust("C", "", false, 0)), "IsShare");
        }

        static void CardState()
        {
            List<Customer> cs = new List<Customer>();
            cs.Add(Cust("Contoso", Blob("stcontosotv01"), true, 90));
            Dictionary<string, int> counts = new Dictionary<string, int>();
            counts["Contoso"] = 64;
            OverviewSnapshot snap = new OverviewSnapshot();
            snap.Devices.Add(Dev("Contoso", "PC1", "2.9.2", Now.AddHours(-1)));
            List<CustomerCard> l = Build(cs, snap, counts, TimeRange.Week, "2.9.2", null, null);
            CustomerCard c = l[0];
            T.Eq("All good", c.State, "nothing to fix: All good");
            T.Eq(0, c.ToFix, "no problems");
            T.Eq("2.9.2", c.Agents, "agents on the newest version show the version");
            T.Eq("On", c.Live, "live view on");
            T.Eq("1 device is on the newest agent.", c.Note, "all good note");
            T.Check(!c.NoteIsProblem, "the note is not a problem");

            // One problem
            Dictionary<string, DateTime> ends = new Dictionary<string, DateTime>();
            ends["Contoso"] = Now.AddDays(2);
            c = Build(cs, snap, counts, TimeRange.Week, "2.9.2", null, ends)[0];
            T.Eq("1 to fix", c.State, "one problem: 1 to fix");
            T.Check(c.NoteIsProblem, "the note is the problem");

            // Two problems
            snap.Devices.Add(Behind(Dev("Contoso", "PC2", "2.9.0", Now.AddHours(-2))));
            c = Build(cs, snap, counts, TimeRange.Week, "2.9.2", null, ends)[0];
            T.Eq("2 to fix", c.State, "two problems: 2 to fix");
            T.Eq(2, c.ToFix, "ToFix is 2");
        }

        static void Priority()
        {
            List<Customer> cs = new List<Customer>();
            cs.Add(Cust("Fabrikam", Blob("stfabrikamtv01"), true, 30));
            OverviewSnapshot snap = new OverviewSnapshot();
            snap.Devices.Add(Behind(Dev("Fabrikam", "PC1", "2.9.0", Now.AddHours(-1))));
            Dictionary<string, DateTime> ends = new Dictionary<string, DateTime>();
            ends["Fabrikam"] = Now.AddDays(2);
            CustomerCard c = Build(cs, snap, null, TimeRange.Week, "2.9.2", null, ends)[0];
            T.Check(c.Note.StartsWith("1 device runs agent 2.9.0"), "an older agent comes before ending links: " + c.Note);
            T.Eq(CardAction.Publish, c.Action, "the button publishes the update");
            T.Eq("Publish agent update", c.ActionText, "button text");

            // Links alone
            snap.Devices.Clear();
            c = Build(cs, snap, null, TimeRange.Week, "2.9.2", null, ends)[0];
            T.Eq("Live view links end in 2 days.", c.Note, "links note");
            T.Eq(CardAction.NewLinks, c.Action, "the button makes new links");
            T.Eq("Live view link\u2026", c.ActionText, "links button text");

            // Links ending in more than 7 days are not a problem, and a live view that is off is not one either.
            ends["Fabrikam"] = Now.AddDays(9);
            c = Build(cs, snap, null, TimeRange.Week, "2.9.2", null, ends)[0];
            T.Eq(0, c.ToFix, "links that end in 9 days are fine");
            ends["Fabrikam"] = Now.AddDays(-1);
            c = Build(cs, snap, null, TimeRange.Week, "2.9.2", null, ends)[0];
            T.Eq(0, c.ToFix, "links that ended are not counted");
            cs[0].Live = null;
            c = Build(cs, snap, null, TimeRange.Week, "2.9.2", null, null)[0];
            T.Eq(0, c.ToFix, "live view off is not a problem");
            T.Eq("Off", c.Live, "live view off");
            T.Eq(CardAction.SetUpLive, c.Action, "live off: the button opens the live view window");
        }

        static void Agents()
        {
            List<Customer> cs = new List<Customer>();
            cs.Add(Cust("Fabrikam", Blob("stfabrikamtv01"), true, 30));
            OverviewSnapshot snap = new OverviewSnapshot();
            for (int i = 0; i < 9; i++) snap.Devices.Add(Behind(Dev("Fabrikam", "OLD" + i, "2.9.0", Now.AddHours(-3))));
            for (int i = 0; i < 29; i++) snap.Devices.Add(Dev("Fabrikam", "NEW" + i, "2.9.2", Now.AddHours(-3)));
            snap.Devices.Add(Dev("Contoso", "OTHER", "1.0.0", Now.AddHours(-3)));
            CustomerCard c = Build(cs, snap, null, TimeRange.Week, "2.9.2", null, null)[0];
            T.Eq("9 older", c.Agents, "9 older");
            T.Eq("9 devices run agent 2.9.0, older than 2.9.2. Publish the agent update.", c.Note, "the note names the version");
            T.Eq(1, c.ToFix, "older agents are one thing to fix");

            // The location of the customer decides what is newest.
            IList<UpdateLocation> places = new List<UpdateLocation> { Place("2.9.0", "Fabrikam") };
            c = Build(cs, snap, null, TimeRange.Week, "2.9.2", places, null)[0];
            T.Eq("2.9.2", c.Agents, "against the version of its own location nothing is older: newest version");
            T.Eq(0, c.ToFix, "nothing to fix");

            // Mixed older versions
            snap.Devices.Add(Behind(Dev("Fabrikam", "OLDER", "2.8.0", Now.AddHours(-3))));
            c = Build(cs, snap, null, TimeRange.Week, "2.9.2", null, null)[0];
            T.Eq("10 older", c.Agents, "two older versions are counted together");
            T.Eq("10 devices run an agent older than 2.9.2. Publish the agent update.", c.Note, "mixed versions");

            // An older agent that started 2 hours ago is still in its 6 hours to update itself: counted, not to fix.
            List<Customer> cn = new List<Customer> { Cust("Northwind", Blob("stnorthwindtv01"), true, 30) };
            OverviewSnapshot s3 = new OverviewSnapshot();
            OverviewDevice fresh = Dev("Northwind", "NW1", "2.9.0", Now.AddMinutes(-5));
            fresh.D.StartUtc = Now.AddHours(-2);
            s3.Devices.Add(fresh);
            c = Build(cn, s3, null, TimeRange.Week, "2.9.2", null, null)[0];
            T.Eq("1 older", c.Agents, "an agent in its update window is older");
            T.Eq(0, c.ToFix, "an agent in its update window is not to fix");
            T.Eq("All good", c.State, "an agent in its update window: all good");
            T.Eq("1 device runs an older agent. None has missed its update yet.", c.Note, "the note says it has not missed its update");
            s3.Devices.Add(Behind(Dev("Northwind", "NW2", "2.9.0", Now.AddHours(-1))));
            c = Build(cn, s3, null, TimeRange.Week, "2.9.2", null, null)[0];
            T.Eq("2 older", c.Agents, "both older agents are counted");
            T.Eq("1 device runs agent 2.9.0, older than 2.9.2. Publish the agent update.", c.Note, "only the agent that missed its update is to fix");
            T.Eq("No devices seen today.", Build(new List<Customer> { Cust("Z", Blob("stz"), false, 0) }, new OverviewSnapshot(), new Dictionary<string, int>(), TimeRange.Today, null, null, null)[0].Note, "no devices today");

            // Agents that did not upload for more than 2 days, and replaced devices, are not counted.
            OverviewSnapshot s2 = new OverviewSnapshot();
            s2.Devices.Add(Dev("Fabrikam", "GONE", "2.9.0", Now.AddDays(-3)));
            OverviewDevice sup = Dev("Fabrikam", "SUP", "2.9.0", Now.AddHours(-1));
            sup.Superseded = true;
            s2.Devices.Add(sup);
            c = Build(cs, s2, null, TimeRange.Week, "2.9.2", null, null)[0];
            T.Eq("\u2013", c.Agents, "no agent seen lately: a dash");
            T.Eq(0, c.ToFix, "no problem without agents");

            // No snapshot yet
            c = Build(cs, null, null, TimeRange.Week, "2.9.2", null, null)[0];
            T.Eq("\u2013", c.Agents, "no snapshot: a dash");
        }

        static void Keep()
        {
            T.Eq("30 d", CustomerCards.KeepText(30), "30 d");
            T.Eq("90 d", CustomerCards.KeepText(90), "90 d");
            T.Eq("180 d", CustomerCards.KeepText(180), "180 d");
            T.Eq("1 year", CustomerCards.KeepText(365), "1 year");
            List<Customer> cs = new List<Customer>();
            cs.Add(Cust("A", Blob("sta"), false, 0));
            cs.Add(Cust("B", Blob("stb"), false, 90));
            cs.Add(Cust("C", Blob("stc"), false, 365));
            cs.Add(Cust("D", Blob("std"), false, 17));
            List<CustomerCard> l = Build(cs, null, null, TimeRange.Week, null, null, null);
            T.Eq("30 d", Find(l, "A").Keep, "never chosen: the default 30 d");
            T.Eq("90 d", Find(l, "B").Keep, "90 d from KeepDays");
            T.Eq("1 year", Find(l, "C").Keep, "1 year from KeepDays");
            T.Eq("30 d", Find(l, "D").Keep, "a value that is not a choice: the default");
        }

        static void Devices()
        {
            List<Customer> cs = new List<Customer>();
            cs.Add(Cust("Contoso", Blob("stcontosotv01"), false, 0));
            cs.Add(Cust("Fabrikam", Blob("stfabrikamtv01"), false, 0));
            Dictionary<string, int> counts = new Dictionary<string, int>();
            counts["contoso"] = 64;
            List<CustomerCard> l = Build(cs, null, counts, TimeRange.Month, null, null, null);
            T.Eq("64", Find(l, "Contoso").Devices, "the number comes from the counts, whatever the case");
            T.Eq("0", Find(l, "Fabrikam").Devices, "not in the counts: 0");
            T.Eq("Devices, last 30 days", Find(l, "Contoso").DevicesLabel, "the label names the range");
            l = Build(cs, null, null, TimeRange.Week, null, null, null);
            T.Eq("\u2013", Find(l, "Contoso").Devices, "counts not known: a dash");

            // The count from the snapshot follows the range.
            OverviewSnapshot snap = new OverviewSnapshot();
            snap.Devices.Add(Dev("Contoso", "A", "2.9.2", Now.AddHours(-2)));
            snap.Devices.Add(Dev("Contoso", "A", "2.9.2", Now.AddHours(-5)));
            snap.Devices.Add(Dev("Contoso", "B", "2.9.2", Now.AddDays(-2)));
            snap.Devices.Add(Dev("Contoso", "C", "2.9.2", Now.AddDays(-6)));
            snap.Devices.Add(Dev("Fabrikam", "D", "2.9.2", Now.AddHours(-30)));
            Dictionary<string, int> c24 = CustomerCards.CountFromSnapshot(snap, TimeRange.Day, Now);
            Dictionary<string, int> c7 = CustomerCards.CountFromSnapshot(snap, TimeRange.Week, Now);
            Dictionary<string, int> c3 = CustomerCards.CountFromSnapshot(snap, TimeRange.ThreeDays, Now);
            T.Eq(1, c24["Contoso"], "24 hours: one device, listed twice");
            T.Check(!c24.ContainsKey("Fabrikam"), "24 hours: Fabrikam's device was 30 hours ago");
            T.Eq(2, c3["Contoso"], "3 days: A and B");
            T.Eq(3, c7["Contoso"], "7 days: A, B and C");
            T.Eq(1, c7["Fabrikam"], "7 days: Fabrikam");
            T.Eq(0, CustomerCards.CountFromSnapshot(null, TimeRange.Week, Now).Count, "no snapshot: no counts");
        }

        static void NoData()
        {
            List<Customer> cs = new List<Customer>();
            cs.Add(Cust("Northwind", Blob("stnorthwindtv01"), false, 0));
            Dictionary<string, int> counts = new Dictionary<string, int>();
            CustomerCard c = Build(cs, new OverviewSnapshot(), counts, TimeRange.Week, "2.9.2", null, null)[0];
            T.Eq("0", c.Devices, "no devices: 0");
            T.Eq("All good", c.State, "a customer with no data has nothing to fix");
            T.Eq("No devices seen in the last 7 days.", c.Note, "no data note");
            T.Eq("\u2013", c.Agents, "no agents");
            T.Eq(CardAction.SetUpLive, c.Action, "button");

            // No storage and no SCCM: read from Intune, nothing to fix, and the button adds the agent (3.1.5; it was
            // "1 to fix" with Edit before).
            cs.Add(Cust("Empty", "", false, 0));
            CustomerCard e = Find(Build(cs, null, null, TimeRange.Week, null, null, null), "Empty");
            T.Eq("All good", e.State, "no storage: nothing to fix");
            T.Eq(CardAction.AddAgent, e.Action, "no storage: add the agent");
            T.Check(!e.HasStorage, "HasStorage is false");
            // SCCM only is fine.
            Customer s = Cust("Woodgrove", "", false, 0);
            s.SccmServer = "CM01.woodgrove.test";
            CustomerCard w = Build(new List<Customer> { s }, null, null, TimeRange.Week, null, null, null)[0];
            T.Eq("All good", w.State, "SCCM only has nothing to fix");

            T.Eq(0, CustomerCards.Build(null, null, null, TimeRange.Week, null, null, null, Now).Count, "no customers: no cards");
            T.Eq(0, CustomerCards.Build(new List<Customer>(), null, null, TimeRange.Week, null, null, null, Now).Count, "an empty book: no cards");
        }

        static void Order()
        {
            List<Customer> cs = new List<Customer>();
            cs.Add(Cust("Contoso", Blob("sta"), false, 0));
            cs.Add(Cust("Adatum", Blob("stb"), false, 0));
            cs.Add(Cust("Woodgrove", Blob("stc"), false, 0));
            cs.Add(Cust("Northwind", Blob("std"), false, 0));
            Dictionary<string, DateTime> ends = new Dictionary<string, DateTime>();
            ends["Woodgrove"] = Now.AddDays(1.5);
            ends["Northwind"] = Now.AddDays(3);
            List<CustomerCard> l = Build(cs, null, null, TimeRange.Week, null, null, ends);
            string order = l[0].Name + "," + l[1].Name + "," + l[2].Name + "," + l[3].Name;
            T.Eq("Northwind,Woodgrove,Adatum,Contoso", order, "to fix first, then by name");
        }

        static void Links()
        {
            T.Eq("Live view links end in 2 days.", CustomerCards.LinksText(Now.AddDays(2), Now), "2 days");
            T.Eq("Live view links end in 2 days.", CustomerCards.LinksText(Now.AddDays(1.4), Now), "rounded up");
            T.Eq("Live view links end in less than a day.", CustomerCards.LinksText(Now.AddHours(5), Now), "less than a day");
            T.Eq("Live view links end in 7 days.", CustomerCards.LinksText(Now.AddDays(7), Now), "7 days");

            LiveViewLinks links = new LiveViewLinks();
            LiveLink a = new LiveLink(); a.Id = "a"; a.ExpiresUtc = Now.AddDays(5);
            LiveLink b = new LiveLink(); b.Id = "b"; b.ExpiresUtc = Now.AddDays(2);
            LiveLink gone = new LiveLink(); gone.Id = "c"; gone.ExpiresUtc = Now.AddDays(-1);
            links.Links.Add(a); links.Links.Add(b); links.Links.Add(gone);
            DateTime? end = CustomerCards.SoonestEnd(links, Now);
            T.Check(end.HasValue && end.Value == Now.AddDays(2), "the soonest active end");
            T.Check(!CustomerCards.SoonestEnd(new LiveViewLinks(), Now).HasValue, "no links: none");
            T.Check(!CustomerCards.SoonestEnd(null, Now).HasValue, "null: none");
        }

        static void Actions()
        {
            List<Customer> cs = new List<Customer>();
            cs.Add(Cust("Contoso", Blob("sta"), true, 90));
            cs.Add(Cust("Adatum", @"\\FS01\TrackVice$\Adatum", true, 30));
            List<CustomerCard> l = Build(cs, null, null, TimeRange.Week, null, null, null);
            T.Eq(CardAction.OpenLive, Find(l, "Contoso").Action, "live on: open live view");
            T.Eq("Open live view", Find(l, "Contoso").ActionText, "text");
            T.Eq(CardAction.OpenShare, Find(l, "Adatum").Action, "a share: open share");
            T.Eq("Open share", Find(l, "Adatum").ActionText, "share text");
            T.Eq("File share: no live view or history records.", Find(l, "Adatum").Note, "share note");
            T.Eq("Off", Find(l, "Adatum").Live, "a share has no live view, whatever the setting says");
            T.Check(Find(l, "Adatum").IsShare, "IsShare");
        }

        static string Src(string path)
        {
            return File.ReadAllText(path.Replace('/', Path.DirectorySeparatorChar));
        }

        // The page: only existing dialogs, and the rules of the contract.
        static void Source()
        {
            string page = Src("src/Ui.V3Customers.cs");
            T.Check(!page.Contains("Book.Current ="), "the page never assigns Book.Current");
            T.Check(!page.Contains("CustomerUi.Switch("), "the page never switches the customer in use");
            T.Check(!page.Contains("SetCurrent("), "the page never calls SetCurrent");
            T.Check(!page.Contains("SetLayout("), "the page never calls SetLayout");
            T.Check(!page.Contains("Stores.Open") && !page.Contains(".List(") && !page.Contains("ConnectSccm"), "the page reads no storage itself");
            T.Check(page.Contains("OpenSetupCheck(") && page.Contains("OpenKeepData(") && page.Contains("OpenLiveView(") && page.Contains("OpenAddCustomer(false)"), "the buttons call the existing windows");
            T.Check(page.Contains("PublishDialog.ForCustomer(") && page.Contains("CustomersPage("), "Publish agent update and Manage customers are the existing dialogs");
            T.Check(page.Contains("public override void Shot(") && page.Contains("public override void Deactivate("), "the page has Shot and Deactivate");
            T.Check(page.Contains("UsesTimeRange { get { return true; } }") && page.Contains("UsesSnapshot { get { return true; } }") && page.Contains("UsesCustomerFilter { get { return true; } }"), "range, snapshot and customer filter");
            T.Check(page.Contains("Safe.Wrap(") || page.Contains("Safe.Run("), "handlers are wrapped");
            T.Check(!page.Contains("?.") && !page.Contains("$\""), "C# 5 only");
            // Every += on a long-lived event has its -= in the page.
            int add = Count(page, "CustomerUi.Switched +=");
            int del = Count(page, "CustomerUi.Switched -=");
            T.Check(add == del, "CustomerUi.Switched is unsubscribed: " + add + "/" + del);
            string cards = Src("src/CustomerCards.cs");
            T.Check(!cards.Contains("System.Windows.Forms") && !cards.Contains("System.Drawing"), "CustomerCards has no UI");
            T.Check(!cards.Contains("Stores.Open") && !cards.Contains("YourStorage") && !cards.Contains("Secret."), "CustomerCards reads nothing");
            // Classic stays: the classic dialog is not edited.
            T.Check(!Src("src/Ui.Customers.cs").Contains("V3"), "Ui.Customers.cs knows nothing of the new layout");
        }

        static int Count(string s, string what)
        {
            int n = 0, i = 0;
            while ((i = s.IndexOf(what, i, StringComparison.Ordinal)) >= 0) { n++; i += what.Length; }
            return n;
        }
    }
}
