namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Runtime.Serialization;
    using System.Runtime.Serialization.Json;
    using System.Text;

    // 3.1.4: the task sequence window for a customer that is not the one in use, the package line on a customer's card, and
    // what an upgrade from 3.1.3 keeps.
    public static class V314RevUiTests
    {
        public static void Run()
        {
            OtherCustomerSite();
            OtherCustomerSource();
            OtherCustomerCode();
            CardLine();
            WaysFromAndFor313();
            PrefsFromAndFor313();
            Crumb();
        }

        // "This PC / vm" was drawn as "This P / vm": the first part got half the width even when both parts fit.
        static void Crumb()
        {
            T.Eq(50, WatchHead.CrumbRoot(50, 20, 100, 26, 40), "crumb: both parts fit, so the first is whole");
            T.Eq(50, WatchHead.CrumbRoot(50, 24, 100, 26, 40), "crumb: also when they just fit");
            T.Eq(87, WatchHead.CrumbRoot(120, 60, 200, 26, 40), "crumb: too long for the room: at most half");
            T.Eq(74, WatchHead.CrumbRoot(120, 100, 200, 26, 40), "crumb: and at most what the device name leaves");
            T.Eq(40, WatchHead.CrumbRoot(120, 200, 200, 26, 40), "crumb: but never under the least");
            T.Eq(60, WatchHead.CrumbRoot(60, 150, 240, 26, 40), "crumb: a short first part beside a long name stays whole");
            T.Eq(50, WatchHead.CrumbRoot(50, -1, 80, 26, 40), "crumb: alone it has the whole width");
            T.Eq(60, WatchHead.CrumbRoot(90, -1, 60, 26, 40), "crumb: and is cut only at the width itself");
        }

        static Customer Cust(string name, string server, string site, string location)
        {
            Customer c = new Customer();
            c.Name = name;
            c.SccmServer = server ?? "";
            c.SccmSite = site ?? "";
            c.AgentLocation = location ?? "";
            return c;
        }

        // The window for another customer's card connects to that customer's SMS Provider, or to none.
        static void OtherCustomerSite()
        {
            Customer fab = Cust("Fabrikam", "cm02.fabrikam.com", "F01", "");
            TsAgentTarget t = TsAgentTarget.For(fab, "tv1:made-up-code-of-fabrikam");
            t.UseSiteOf(fab, false, "cm09.fabrikam.com");
            T.Check(t.OtherCustomer && t.SmsServer == "cm02.fabrikam.com" && t.SiteCode == "F01", "other: its own SMS Provider and site code");
            Customer bare = Cust("Fabrikam", "", "", "");
            t = TsAgentTarget.For(bare, null);
            t.UseSiteOf(bare, false, "cm09.fabrikam.com");
            T.Check(t.OtherCustomer && t.SmsServer == "cm09.fabrikam.com" && t.SiteCode == "", "other: else the server its steps were put on, and no site code of another site");
            t.UseSiteOf(bare, false, null);
            T.Check(t.OtherCustomer && t.SmsServer == "" && t.SiteCode == "", "other: with neither, no server: never the one of the customer in use");
            T.Check(t.NoServerText.Contains("Fabrikam"), "other: and the window says whose server is missing");
            t.UseSiteOf(fab, true, "cm09.fabrikam.com");
            T.Check(!t.OtherCustomer && t.SmsServer == null && t.SiteCode == null, "other: the customer in use reads the server saved on this PC");
        }

        // The source folder saved on this PC belongs to the site of the customer in use. Offered for another customer's
        // site, a new package there would be made in that folder, with the other customer's code file in it.
        static void OtherCustomerSource()
        {
            const string saved = @"\\cm01.contoso.com\Sources\TrackVice", own = @"\\cm02.fabrikam.com\Sources\TrackVice";
            Customer fab = Cust("Fabrikam", "cm02.fabrikam.com", "F01", "");
            TsAgentTarget t = TsAgentTarget.For(fab, "tv1:made-up-code-of-fabrikam");
            t.UseSiteOf(fab, false, null);
            T.Eq("", t.StartSource(saved, null), "source: the folder of the customer in use is not offered for another customer's site");
            T.Eq(own, t.StartSource(saved, own), "source: that customer's own folder is");
            T.Check(!t.SavesSource, "source: and its folder does not become the folder of this PC");
            t.UseSiteOf(fab, true, null);
            T.Eq(saved, t.StartSource(saved, null), "source: the customer in use starts with the folder saved on this PC, as before");
            T.Eq(own, t.StartSource(saved, " " + own + " "), "source: or with the one recorded for it");
            T.Check(t.SavesSource, "source: and saves the folder it used");
            T.Eq("", t.StartSource(null, null), "source: nothing saved, nothing offered");
        }

        static void OtherCustomerCode()
        {
            Customer fab = Cust("Fabrikam", "cm02.fabrikam.com", "F01", "");
            TsAgentTarget none = TsAgentTarget.For(fab, null);
            T.Check(none.Customer == "Fabrikam" && none.Code == null && none.Problem != null, "code: a customer without a code on this PC gets none, and the steps cannot be made");
            T.Check(none.Destination == "Fabrikam, no customer code yet", "code: the window says so: " + none.Destination);
            TsAgentTarget with = TsAgentTarget.For(fab, "tv1:made-up-code-of-fabrikam");
            T.Check(with.Code == "tv1:made-up-code-of-fabrikam" && with.Destination == "Fabrikam, with its customer code" && !with.Destination.Contains("tv1:"), "code: its own code, never shown in the line at the top");
            Customer share = Cust("Adatum", "", "", @"\\FS01\TrackVice$\Adatum");
            TsAgentTarget s = TsAgentTarget.For(share, "tv1:a-code-that-is-not-used");
            T.Check(s.IsShare && s.Code == null && !s.Command(true).Contains("tv1:"), "code: a customer on a file share has no code in its steps");
            T.Check(TsAgentTarget.CanHave(share, false) && TsAgentTarget.CanHave(fab, true) && !TsAgentTarget.CanHave(fab, false) && !TsAgentTarget.CanHave(null, true), "code: the card offers the window only where it can do something");
        }

        static CustomerWay Way(string customer, string server, string source, bool ts)
        {
            CustomerWays w = new CustomerWays();
            if (ts) w.RecordTs(customer, "Windows 11 24H2 Standard", "P0100231", server, "P0100412", false);
            w.RecordSource(customer, source);
            return w.Find(customer);
        }

        // "Task sequence package has 3.1.2 · Update" on the card of a customer on a file share or its own storage.
        static void CardLine()
        {
            const string src = @"\\cm01.contoso.com\Sources\TrackVice", saved = @"\\cm01.contoso.com\Sources\Old";
            T.Eq(src, TsPackageCheck.CardSource(Way("Contoso", "cm01.contoso.com", src, true), false, "cm05.fabrikam.com", saved), "card: the folder recorded for the customer, in use or not");
            T.Eq(saved, TsPackageCheck.CardSource(Way("Contoso", "cm01.contoso.com", null, true), true, "CM01.contoso.com", saved), "card: for the customer in use, the folder saved on this PC when its steps are on the SMS Provider saved now");
            T.Eq("", TsPackageCheck.CardSource(Way("Contoso", "cm01.contoso.com", null, true), false, "cm01.contoso.com", saved), "card: never the saved folder for a customer that is not in use");
            T.Eq("", TsPackageCheck.CardSource(Way("Contoso", "cm01.contoso.com", null, true), true, "cm05.fabrikam.com", saved), "card: nor when the saved SMS Provider is another");
            T.Eq("", TsPackageCheck.CardSource(Way("Contoso", "cm01.contoso.com", null, true), true, "", saved), "card: nor without a saved SMS Provider");
            T.Eq("", TsPackageCheck.CardSource(null, true, "cm01.contoso.com", saved), "card: a customer nothing is recorded for has no line");
            T.Eq("", TsPackageCheck.CardSource(Way("Contoso", "cm01.contoso.com", null, true), true, "cm01.contoso.com", @"C:\Sources\TrackVice"), "card: a saved folder that is no share is not looked in");
            T.Eq("Task sequence package has 3.1.2", TsPackageCheck.CardText("3.1.2"), "card: the words");
            T.Eq("Update the package", TsPackageCheck.CardLink, "card: and the link");
            // The look reads only the file in the folder, and says nothing when it cannot.
            MemoryFiles f = new MemoryFiles();
            f.Versions[FileSys.ExeIn(src)] = "3.1.2";
            int asked = 0;
            T.Eq("3.1.2", TsPackageCheck.Older(src, delegate { asked++; return null; }, f, "3.1.4"), "card: an older package is found from its folder");
            T.Eq(0, asked, "card: without asking the site");
            T.Check(TsPackageCheck.Older(src, null, f, "3.1.2") == null, "card: a package of this version has no line");
            T.Check(TsPackageCheck.Older(@"\\cm01.contoso.com\Sources\Gone", null, f, "3.1.4") == null, "card: a folder that cannot be read has no line");
            T.Check(TsPackageCheck.Older("", null, f, "3.1.4") == null, "card: no folder, no line and no look at a site");
            CustomerCard card = new CustomerCard();
            T.Eq("", card.TsNote, "card: a card has no line until one was found");
        }

        // The setting as 3.1.3 wrote and reads it: no source folder.
        [DataContract(Namespace = "")]
        sealed class Way313
        {
            [DataMember(Order = 1)] public string Customer = "";
            [DataMember(Order = 7, EmitDefaultValue = false)] public bool Ts;
            [DataMember(Order = 8, EmitDefaultValue = false)] public string TsName = "";
            [DataMember(Order = 10, EmitDefaultValue = false)] public string TsServer = "";
            [DataMember(Order = 11, EmitDefaultValue = false)] public string TsPackageId = "";
        }

        static void WaysFromAndFor313()
        {
            // What 3.1.3 wrote is read as it was.
            const string old = "[{\"Customer\":\"Contoso\",\"Ts\":true,\"TsName\":\"Windows 11 24H2 Standard\",\"TsId\":\"P0100231\",\"TsServer\":\"cm01.contoso.com\",\"TsPackageId\":\"P0100412\"}]";
            CustomerWays w = CustomerWays.Parse(old);
            CustomerWay c = w.Find("Contoso");
            T.Check(c != null && c.Ts && c.TsServer == "cm01.contoso.com" && c.TsPackageId == "P0100412" && c.TsSource == null, "313: the record of 3.1.3 is read, with no source folder");
            T.Check(!w.Text().Contains("TsSource"), "313: and written back without a field 3.1.3 does not know");
            // A source folder is added only by its own record.
            w.RecordSource("Contoso", @"\\cm01.contoso.com\Sources\TrackVice");
            T.Eq(@"\\cm01.contoso.com\Sources\TrackVice", w.Find("Contoso").TsSource, "313: the folder is recorded for its customer");
            T.Check(w.Find("Contoso").Ts && w.Find("Contoso").TsPackageId == "P0100412", "313: and the steps recorded before stay");
            w.RecordSource("Contoso", @"C:\Sources\TrackVice");
            w.RecordSource("Contoso", "");
            w.RecordSource("", @"\\cm01.contoso.com\Sources\Other");
            T.Eq(@"\\cm01.contoso.com\Sources\TrackVice", w.Find("Contoso").TsSource, "313: a folder that is no share, or none, changes nothing");
            T.Check(CustomerWays.CleanSource(@"\\cm01\s\" + new string('a', 300)) == null && CustomerWays.CleanSource("\\\\cm01\\s\\a\tb") == null, "313: a folder too long or with a control character is not kept");
            string text = w.Text();
            T.Check(CustomerWays.Parse(text).Find("Contoso").TsSource == @"\\cm01.contoso.com\Sources\TrackVice", "313: the folder comes back from the setting");
            // 3.1.3 reads what 3.1.4 wrote: the field it does not know is passed over.
            List<Way313> back;
            using (MemoryStream ms = new MemoryStream(Encoding.UTF8.GetBytes(text)))
                back = (List<Way313>)new DataContractJsonSerializer(typeof(List<Way313>)).ReadObject(ms);
            T.Check(back.Count == 1 && back[0].Customer == "Contoso" && back[0].Ts && back[0].TsServer == "cm01.contoso.com" && back[0].TsPackageId == "P0100412", "313: an older TrackVice reads the setting with the new field in it");
            // A rename and a removal take the folder with the customer.
            w.Rename("Contoso", "Contoso Ltd");
            T.Check(w.Find("Contoso") == null && w.Find("Contoso Ltd").TsSource == @"\\cm01.contoso.com\Sources\TrackVice", "313: a rename moves the folder with the customer");
            w.Remove("Contoso Ltd");
            T.Check(w.Find("Contoso Ltd") == null, "313: and a removal takes it away");
        }

        static void PrefsFromAndFor313()
        {
            // Watch: the folds a device had in 3.1.3 (phase keys) are read, and the new setting has its own name.
            MemorySettingStore store = new MemorySettingStore();
            store.Set(WatchPrefs.GroupsKey, "CONTOSO-PC117\tts:group:prepare disk=1,ts:group:applications=0");
            store.Set(WatchPrefs.RowsKey, "compact");
            WatchPrefs p = new WatchPrefs(store);
            Dictionary<string, bool> f = p.Folds("CONTOSO-PC117");
            T.Check(f.Count == 2 && f["ts:group:prepare disk"] && !f["ts:group:applications"] && p.Compact, "313: the folds and the row size kept by 3.1.3 are read");
            T.Check(!p.ShowSkipped && store.Get(WatchPrefs.SkippedKey) == null, "313: skipped steps are hidden until asked for, and nothing is written for it by itself");
            p.ShowSkipped = true;
            T.Check(store.Get(WatchPrefs.GroupsKey) == "CONTOSO-PC117\tts:group:prepare disk=1,ts:group:applications=0" && store.Get(WatchPrefs.RowsKey) == "compact", "313: the new setting changes none that 3.1.3 reads");
            // A fold of a later part of a group ("#2") is a key 3.1.3 keeps as any other.
            f["ts:group:applications#2"] = true;
            p.SetFolds("CONTOSO-PC117", f);
            List<KeyValuePair<string, Dictionary<string, bool>>> all = WatchPrefs.Decode(store.Get(WatchPrefs.GroupsKey));
            T.Check(all.Count == 1 && all[0].Value.Count == 3 && all[0].Value["ts:group:applications#2"], "313: a key of 3.1.4 stays in the format 3.1.3 reads");
        }
    }
}
