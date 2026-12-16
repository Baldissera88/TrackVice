namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    // 3.0.2, package D: Hide from the dashboard. Nothing is deleted; the device is left out of the counts.
    public static class V302HiddenTests
    {
        static readonly DateTime Now = new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc);

        public static void Run()
        {
            Basics();
            File_();
            Overview();
            Lists();
        }

        static void Basics()
        {
            HiddenDevices h = new HiddenDevices(null);
            T.Eq(0, h.Count(), "nothing is hidden at first");
            T.Eq(2, h.Hide("Contoso", new string[] { "NWIND-1", "nwind-2", "NWIND-1" }), "two devices are new");
            T.Check(h.Is("Contoso", "nwind-1"), "case is ignored");
            T.Check(h.Is("contoso", "NWIND-2"), "and the customer's case too");
            T.Check(!h.Is("Fabrikam", "NWIND-1"), "another customer's device with the same name is not hidden");
            T.Check(!h.Is("Contoso", "NWIND-10"), "NWIND-10 is not NWIND-1");
            T.Eq(1, h.Show("Contoso", new string[] { "NWIND-1", "NWIND-9" }), "Show again brings one back");
            T.Check(!h.Is("Contoso", "NWIND-1"), "it is shown");
            T.Eq(1, h.Count("Contoso"), "one is left");
            T.Eq(0, h.Hide("", new string[] { "X" }), "a customer without a name hides nothing");
        }

        static void File_()
        {
            string dir = Path.Combine(Path.GetTempPath(), "tv302-hidden-" + Guid.NewGuid().ToString("N"));
            string path = Path.Combine(dir, "hidden-devices.json");
            try
            {
                HiddenDevices h = new HiddenDevices(path);
                h.Hide("Contoso", new string[] { "NWIND-1", "NWIND-2" });
                h.Hide("Fabrikam", new string[] { "FAB-1" });
                HiddenDevices again = new HiddenDevices(path);
                T.Eq(2, again.Count("Contoso"), "the list round-trips: Contoso");
                T.Check(again.Is("Fabrikam", "FAB-1"), "the list round-trips: Fabrikam");
                again.Show("Contoso", new string[] { "NWIND-1", "NWIND-2" });
                T.Eq(0, new HiddenDevices(path).Count("Contoso"), "a shown device stays shown");
                // No file, an empty file and a broken file: nothing is hidden, and nothing throws.
                T.Eq(0, new HiddenDevices(Path.Combine(dir, "none.json")).Count(), "an old install has no file");
                File.WriteAllText(Path.Combine(dir, "empty.json"), "");
                T.Eq(0, new HiddenDevices(Path.Combine(dir, "empty.json")).Count(), "an empty file hides nothing");
                File.WriteAllText(Path.Combine(dir, "broken.json"), "{ not json");
                HiddenDevices b = new HiddenDevices(Path.Combine(dir, "broken.json"));
                T.Eq(0, b.Count(), "a broken file hides nothing");
                b.Hide("Contoso", new string[] { "X-1" });
                T.Check(b.Is("Contoso", "X-1"), "and a new device can be hidden after it");
                File.WriteAllText(Path.Combine(dir, "other.json"), "{\"Kind\":\"something else\",\"Version\":1,\"Customers\":[{\"Customer\":\"Contoso\",\"Devices\":[\"A\"]}]}");
                T.Eq(0, new HiddenDevices(Path.Combine(dir, "other.json")).Count(), "a file of another kind hides nothing");
            }
            finally
            {
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch (Exception) { }
            }
        }

        sealed class Src : IOverviewSource
        {
            public string Customer { get; set; }
            public string Kind { get { return OverviewKinds.Agents; } }
            public int RefreshSeconds { get { return 60; } }
            public List<RemoteDeployment> Rows = new List<RemoteDeployment>();
            public List<RemoteDeployment> List(DateTime sinceUtc) { return Rows; }
            public Session Load(RemoteDeployment d) { return null; }
            public IRemoteCatalog Catalog { get { return null; } }
        }

        static RemoteDeployment Dep(string name, int hoursAgo)
        {
            RemoteDeployment d = new RemoteDeployment();
            d.Key = "sessions/" + name.ToLowerInvariant() + ".json.gz";
            d.Device = name;
            d.User = ""; d.Profile = ""; d.Detail = ""; d.Serial = ""; d.EnrollUser = ""; d.Version = "";
            d.State = State.Succeeded;
            d.StateText = "Done";
            d.StartUtc = Now.AddHours(-hoursAgo - 1);
            d.EndUtc = Now.AddHours(-hoursAgo);
            d.LastUtc = Now.AddHours(-hoursAgo);
            return d;
        }

        static void Overview()
        {
            Src a = new Src(); a.Customer = "Contoso";
            a.Rows.Add(Dep("NWIND-1", 5)); a.Rows.Add(Dep("NWIND-2", 6)); a.Rows.Add(Dep("CONTOSO-LT0417", 3));
            Src b = new Src(); b.Customer = "Fabrikam";
            b.Rows.Add(Dep("NWIND-1", 4));
            OverviewLoader loader = new OverviewLoader(new IOverviewSource[] { a, b });
            loader.Hidden = new HiddenDevices(null);
            OverviewSnapshot snap = loader.Read(Now, true);
            T.Eq(4, snap.Devices.Count, "nothing hidden: four devices");
            loader.Hidden.Hide("Contoso", new string[] { "NWIND-1", "NWIND-2" });
            snap = loader.Read(Now, true);
            T.Eq(2, snap.Devices.Count, "two hidden devices are not counted");
            T.Check(snap.Devices.Exists(delegate (OverviewDevice o) { return o.Customer == "Fabrikam" && o.D.Device == "NWIND-1"; }), "the same name of another customer stays");
            T.Eq(2, snap.Runs.Count, "and the runs of Reports leave them out too");
            loader.Hidden.Show("Contoso", new string[] { "NWIND-1", "NWIND-2" });
            snap = loader.Read(Now, true);
            T.Eq(4, snap.Devices.Count, "Show again brings them back");
            OverviewLoader plain = new OverviewLoader(new IOverviewSource[] { a });
            plain.Hidden = null;
            T.Eq(3, plain.Read(Now, true).Devices.Count, "no list: all devices");
        }

        static void Lists()
        {
            HiddenDevices h = new HiddenDevices(null);
            h.Hide("Contoso", new string[] { "NWIND-1" });
            List<FoundDevice> rows = new List<FoundDevice>();
            foreach (string n in new string[] { "NWIND-1", "NWIND-10" })
            {
                FoundDevice f = new FoundDevice();
                f.Customer = "Contoso";
                f.Device = n;
                rows.Add(f);
            }
            List<FoundDevice> shown = h.Without(rows, delegate (FoundDevice f) { return f.Customer; }, delegate (FoundDevice f) { return f.Device; });
            T.Eq(1, shown.Count, "the devices list leaves out the hidden device");
            T.Eq("NWIND-10", shown[0].Device, "and keeps NWIND-10");
            T.Eq(0, h.Without<FoundDevice>(null, null, null).Count, "no rows, no rows");
        }
    }
}
