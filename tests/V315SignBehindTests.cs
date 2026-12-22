namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    // 3.1.5: after an update, which customers' devices still get an older agent; and the wiring of the pages.
    public static class V315SignBehindTests
    {
        static UpdateLocation Place(string link, params string[] customers)
        {
            UpdateLocation p = new UpdateLocation();
            p.Key = link;
            p.Confirmed = true;
            p.ReadLink = link;
            p.Customers.AddRange(customers);
            return p;
        }

        static void Has(UpdateLocation p, string version)
        {
            p.State = UpdateState.Published;
            p.Version = version;
        }

        public static void Run()
        {
            Banner();
            Once();
            Read();
            Wiring();
        }

        static void Banner()
        {
            List<UpdateLocation> places = new List<UpdateLocation>();
            places.Add(Place("one", "Contoso"));
            places.Add(Place("two", "Fabrikam", "Northwind"));
            AgentBehind a = new AgentBehind();
            a.For("3.1.5");
            T.Eq(2, a.Take(places).Count, "v315 behind: every place is read");
            foreach (UpdateLocation p in places) Has(p, "3.1.4");
            a.Record(places);
            T.Check(a.Shown(places), "v315 behind: shows");
            T.Eq("TrackVice 3.1.5 is installed. The devices of 3 customers still get 3.1.4.", a.Banner(places), "v315 behind: the sentence");
            Has(places[1], "3.1.5");
            a.Record(places);
            T.Eq("TrackVice 3.1.5 is installed. The devices of Contoso still get 3.1.4.", a.Banner(places), "v315 behind: one customer by name");
            Has(places[1], "3.0.0");
            a.Record(places);
            T.Check(a.Banner(places).EndsWith("still get an older version.", StringComparison.Ordinal), "v315 behind: versions differ");

            AgentBehind kept = AgentBehind.Parse(a.Text());
            T.Eq(a.Banner(places), kept.Banner(places), "v315 behind: kept with the settings");
            kept.Later = kept.Running;
            T.Check(!AgentBehind.Parse(kept.Text()).Shown(places), "v315 behind: Later is for this version");
            T.Check(!AgentBehind.Parse("rubbish").Shown(places), "v315 behind: a broken setting");

            places[0].IsYourStorage = true;
            places.RemoveAt(1);
            T.Check(!a.Shown(places), "v315 behind: Hosted storage alone has its own banner");
        }

        static void Once()
        {
            List<UpdateLocation> places = new List<UpdateLocation>();
            places.Add(Place("one", "Contoso"));
            UpdateLocation guess = Place("guess", "Fabrikam");
            guess.Confirmed = false;
            places.Add(guess);
            places.Add(Place("", "Northwind"));
            AgentBehind a = new AgentBehind();
            a.For("3.1.5");
            T.Eq(1, a.Take(places).Count, "v315 once: only a place that is known and can be read");
            T.Eq(0, AgentBehind.Parse(a.Text()).Take(places).Count, "v315 once: not again for this version, answered or not");
            a.For("3.1.6");
            T.Eq(1, a.Take(places).Count, "v315 once: again after the next update");
            places[0].State = UpdateState.Failed;
            a.Record(places);
            T.Check(!a.Shown(places), "v315 once: a place that could not be read is left out");
            Has(places[0], "3.1.4");
            places[0].OtherKey = true;
            a.Record(places);
            T.Check(!a.Shown(places), "v315 once: nor one with another update key");
        }

        sealed class Empty : ISessionStore, IFindStore
        {
            public string Title { get { return "test"; } }
            public void Put(string name, byte[] data, Dictionary<string, string> meta) { throw new InvalidOperationException("read only"); }
            public List<StoreEntry> List(string prefix) { return new List<StoreEntry>(); }
            public byte[] Get(string name) { return null; }
            public byte[] Find(string name) { return null; }
        }

        static void Read()
        {
            List<UpdateLocation> places = new List<UpdateLocation>();
            places.Add(Place("fast", "Contoso"));
            places.Add(Place("slow", "Fabrikam"));
            System.Threading.ManualResetEvent hold = new System.Threading.ManualResetEvent(false);
            List<UpdateLocation> got = AgentBehind.Read(places, delegate (string where)
            {
                if (where == "slow") hold.WaitOne(10000);
                return new Empty();
            }, null, 1500);
            hold.Set();
            T.Check(got.Count == 1 && got[0].Key == "fast", "v315 read: a slow storage is left out");
        }

        static string Source(string file)
        {
            return File.ReadAllText(Path.Combine("src", file));
        }

        static void Wiring()
        {
            string ui = Source("Ui.AgentBehind.cs");
            T.Check(ui.Contains("start.Shot != null || start.Demo != null || FeedbackBlocked() != null") && ui.Contains("th.IsBackground = true;"), "v315 wiring: not in demo, WinPE or as SYSTEM, and off the window's thread");
            T.Check(!ui.Contains("PublishNow("), "v315 wiring: nothing is published by itself");
            T.Check(Source("Ui.MainForm.cs").Contains("CheckCustomerStorages();"), "v315 wiring: checked at start");
            foreach (string file in new string[] { "Ui.Remote.cs", "Ui.SetupWizard.cs", "Ui.Offboard.cs", "Ui.NewCustomer.cs", "Ui.YourStorage.cs" })
            {
                string s = Source(file);
                T.Check(s.Contains("AdminCopy.Copy(") || s.Contains("AdminButton(") || s.Contains("CopyAdminMessage"), "v315 wiring: Copy message to admin in " + file);
                T.Check(!s.Contains("\"Hello,"), "v315 wiring: the text of the message is not written again in " + file);
            }
            string wizard = Source("Ui.SetupWizard.cs");
            T.Check(wizard.Contains("AdminConsent.FirstTime") && wizard.Contains("This is a second sign-in"), "v315 wiring: the sentences of the sign-in pages");
            T.Check(wizard.Contains("SetupAsk.Lines(") && wizard.Contains("SetupWaiting.CopyLabel"), "v315 wiring: You need, and the quick test");
            T.Check(!Source("SetupNeeds.cs").Contains("shows a code to enter"), "v315 wiring: no code promised for the browser sign-in");
        }
    }
}
