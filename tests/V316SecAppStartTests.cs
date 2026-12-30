namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    // 3.1.6: what TrackVice reads by itself after an update. Storage behind an https link, and the file share of the
    // customer in use only: the Windows account is not offered to the server of another customer.
    public static class V316SecAppStartTests
    {
        static UpdateLocation Share(string customer, string path)
        {
            UpdateLocation p = new UpdateLocation();
            p.Key = "folder:" + path.ToLowerInvariant();
            p.Folder = path;
            p.ReadLink = p.WriteLink = path;
            p.Confirmed = true;
            p.Customers.Add(customer);
            return p;
        }

        static UpdateLocation Link(string customer, string link)
        {
            UpdateLocation p = new UpdateLocation();
            p.Key = link;
            p.Account = customer.ToLowerInvariant();
            p.Container = "trackvice-agent";
            p.ReadLink = link;
            p.Confirmed = true;
            p.Customers.Add(customer);
            return p;
        }

        static List<UpdateLocation> Places()
        {
            List<UpdateLocation> l = new List<UpdateLocation>();
            l.Add(Share("Contoso", @"\\contoso-fs01\trackvice$"));
            l.Add(Share("Fabrikam", @"\\fabrikam-fs01\trackvice$"));
            l.Add(Link("Northwind", "https://northwind.blob.core.windows.net/trackvice-agent?sv=2022-11-02&sp=r&sig=abc"));
            l.Add(Share("Adatum", @"D:\TrackVice"));
            return l;
        }

        static string Names(List<UpdateLocation> l)
        {
            List<string> n = new List<string>();
            foreach (UpdateLocation p in l) n.Add(p.Customers[0]);
            n.Sort(StringComparer.Ordinal);
            return string.Join(",", n.ToArray());
        }

        public static void Run()
        {
            T.Check(AgentBehind.ReadsByLink(Link("Northwind", "https://northwind.blob.core.windows.net/trackvice-agent?sig=abc")), "start: an https link needs no Windows sign-in");
            T.Check(!AgentBehind.ReadsByLink(Share("Contoso", @"\\contoso-fs01\trackvice$")) && !AgentBehind.ReadsByLink(Share("Adatum", @"D:\TrackVice")), "start: a share or a folder does");
            T.Check(!AgentBehind.ReadsByLink(Link("Tailspin", "http://tailspin.example/trackvice-agent")) && !AgentBehind.ReadsByLink(Link("Tailspin", @"\\tailspin-fs01\share")), "start: only https counts as a link");

            AgentBehind none = new AgentBehind();
            none.For("3.1.6");
            T.Eq("Northwind", Names(none.TakeUnasked(Places(), null)), "start: with no customer in use only the https storage is read");

            AgentBehind a = new AgentBehind();
            a.For("3.1.6");
            T.Eq("Fabrikam,Northwind", Names(a.TakeUnasked(Places(), "fabrikam")), "start: the share of the customer in use, and the https storage");
            T.Eq("", Names(a.TakeUnasked(Places(), "Fabrikam")), "start: once per version");
            // The other customers' shares stay unread, so they are read when their customer is taken into use.
            T.Eq("Contoso", Names(a.TakeUnasked(Places(), "Contoso")), "start: another customer's share is read when that customer is in use");
            T.Eq("Adatum", Names(a.TakeUnasked(Places(), "Adatum")), "start: a folder path counts as a share: a drive letter can be a network drive");

            // What a share that was read holds still shows in the bar, as before.
            AgentBehind b = new AgentBehind();
            b.For("3.1.6");
            List<UpdateLocation> places = Places();
            List<UpdateLocation> taken = b.TakeUnasked(places, "Contoso");
            foreach (UpdateLocation p in taken) { p.State = UpdateState.Published; p.Version = "3.1.5"; }
            b.Record(taken);
            T.Check(b.Shown(places) && Names(taken) == "Contoso,Northwind", "start: the bar still shows for what was read");
            T.Eq("Contoso,Northwind", string.Join(",", b.Customers(places).ToArray()), "start: and names those customers only");

            // The old way, Take, is what Publish agent update uses after a click; the start must not use it.
            string ui = File.ReadAllText(Path.Combine("src", "Ui.AgentBehind.cs"));
            int from = ui.IndexOf("void ReadCustomerStorages()", StringComparison.Ordinal), to = ui.IndexOf("void PublishedForCustomers(", StringComparison.Ordinal);
            string reading = from > 0 && to > from ? ui.Substring(from, to - from) : "";
            T.Check(reading.Contains("kept.TakeUnasked(places, CustomerUi.CurrentName)") && !reading.Contains(".Take(places)"), "start: the window reads unasked only what TakeUnasked gives");
            T.Check(ui.Contains("CustomerUi.Switched += switched") && ui.Contains("CustomerUi.Switched -= switched"), "start: a customer taken into use gets its share read");
            int thread = ui.IndexOf("new Thread(", StringComparison.Ordinal), read = ui.IndexOf("AgentBehind.Read(ask", StringComparison.Ordinal);
            T.Check(thread > 0 && read > thread, "start: the reading is done away from the window");
        }
    }
}
