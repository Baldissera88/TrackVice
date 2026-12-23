namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    // 3.1.4: the ways to the task sequence package and back to the classic layout.
    public static class V314UiTsTests
    {
        public static void Run()
        {
            Who();
            Site();
            Words();
            Wiring();
        }

        static Customer Make(string name, string location, string server, string site)
        {
            Customer c = new Customer();
            c.Name = name;
            c.AgentLocation = location;
            c.SccmServer = server;
            c.SccmSite = site;
            return c;
        }

        static void Who()
        {
            Customer share = Make("Contoso", "\\\\fs01\\TrackVice$", "", "");
            Customer web = Make("Fabrikam", "https://fabrikam.blob.core.windows.net/trackvice?sig=made-up", "", "");
            T.Check(TsAgentTarget.CanHave(share, false), "task sequence agent: a file share needs no code");
            T.Check(TsAgentTarget.CanHave(web, true), "task sequence agent: a customer code on this PC");
            T.Check(!TsAgentTarget.CanHave(web, false), "task sequence agent: web storage without a code has none");
            T.Check(!TsAgentTarget.CanHave(null, true), "task sequence agent: no customer");
        }

        static void Site()
        {
            Customer own = Make("Contoso", "", "cm01.contoso.com", "P01");
            Customer none = Make("Fabrikam", "", "", "");
            TsAgentTarget t = TsAgentTarget.ForCode("Contoso", null);
            t.UseSiteOf(own, true, "old.contoso.com");
            T.Check(t.SmsServer == null && t.SiteCode == null, "site: the customer in use has the saved server");
            t.UseSiteOf(own, false, "old.contoso.com");
            T.Eq("cm01.contoso.com/P01", t.SmsServer + "/" + t.SiteCode, "site: another customer has its own server");
            t.UseSiteOf(none, false, "cm02.fabrikam.com");
            T.Eq("cm02.fabrikam.com/", t.SmsServer + "/" + t.SiteCode, "site: else the server its steps were put on");
            t.UseSiteOf(none, false, null);
            T.Eq("", t.SmsServer, "site: never the server of another customer");
        }

        static CommandEntry Entry(string title)
        {
            CommandEntry e = new CommandEntry();
            e.Group = CommandGroups.Pages;
            e.Title = title;
            e.Keywords = TsAgentWords.Keywords;
            return e;
        }

        static void Words()
        {
            // 3.1.5: the window has one name. The names it had before are hidden search words, so they still find it.
            T.Eq("Agent in a task sequence", TsAgentWords.Title, "palette: the one name of the window");
            foreach (string q in new string[] { "sccm", "package", "task sequence", "agent", "update", "osd", "update sccm package", "task sequence agent", "add the agent to a task sequence", "update the sccm package" })
                T.Check(CommandSearch.Score(q, Entry(TsAgentWords.Title)) >= 0, "palette: \"" + q + "\" finds " + TsAgentWords.Title);
            List<CommandEntry> all = new List<CommandEntry>();
            all.Add(Entry(TsAgentWords.Title));
            T.Eq(TsAgentWords.Title, CommandSearch.Search("update", all, 12)[0].Title, "palette: update finds the window");
            T.Eq("The package has TrackVice 3.1.2. This PC runs 3.1.4.", TsAgentWords.Older("3.1.2", "3.1.4"), "window: the older package line");
        }

        static string Source(string file)
        {
            return File.ReadAllText(Path.Combine("src", file));
        }

        static void Wiring()
        {
            string customers = Source("Ui.V3Customers.cs");
            T.Check(customers.Contains("TsAgentTarget.CanHave(c, code)") && customers.Contains("h.TsAgent = delegate (Customer c) { OpenTsAgent(c); };"), "More menu: the task sequence agent of that customer");
            T.Check(customers.Contains("\"Update the agents\\u2026\"") && customers.Contains("\"Live view\\u2026\""), "More menu: Update the agents and live view");
            T.Check(Source("Ui.Devices.cs").Contains("t.UseSiteOf(cur, inUse,"), "window: the site of the customer it is opened for");
            string palette = Source("Ui.CommandPalette.cs");
            T.Check(palette.Contains("TsAgentWords.Title, \"For \" + tsFor, TsAgentWords.Keywords") && !palette.Contains("TsAgentWords.UpdateTitle") && !palette.Contains("TsAgentWords.AddTitle"), "palette: one entry, with the old names as search words");
            string window = Source("Ui.TsAgentSetup.cs");
            T.Check(window.IndexOf("TsAgentWords.Older(", StringComparison.Ordinal) < window.IndexOf("\"What this does\"", StringComparison.Ordinal), "window: the older package is the first row");
            T.Check(window.Contains("TsAgentWords.Next"), "window: what happens after the update");
            string overview = Source("Ui.V3Overview.cs");
            T.Check(overview.Contains("p.BackToClassic += delegate { SetLayoutLater(false, true); };") && overview.Contains("p.ClassicAllowed = LayoutChoice.CanSwitch(layoutPolicy);"), "Overview: back to classic, unless a policy fixes the layout");
        }
    }
}
