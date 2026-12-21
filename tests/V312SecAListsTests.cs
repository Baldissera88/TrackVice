namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    // 3.1.2: the device lists kept for Overview are deleted when they are old, with their customer and with a device.
    public static class V312SecAListsTests
    {
        public static void Run()
        {
            string root = V312SecASignOutTests.Folder(), folder = Path.Combine(root, "OverviewLists");
            try
            {
                DateTime now = DateTime.UtcNow, at;
                OverviewListCache c = new OverviewListCache(folder);
                c.Save("Contoso", OverviewKinds.Agents, V312SecACustomerTests.Rows("PC-1", "PC-2"), now);
                c.Save("Contoso", OverviewKinds.Sccm, V312SecACustomerTests.Rows("pc-1"), now);
                c.Save("Fabrikam", OverviewKinds.Agents, V312SecACustomerTests.Rows("PC-1", "PC-3"), now);

                ForgetPlan p = LocalData.Plan(" pc-1 ", null, null, null, c);
                T.Check(p.Any && p.ListRows == 3 && p.Text().Contains("3 rows in the device lists"), "lists: Forget a device finds its rows: " + p.Text());
                T.Eq(2, c.Load("Contoso", OverviewKinds.Agents, now, out at).Count, "lists: the plan changes nothing");
                LocalData.Forget(p, null, null, null, c);
                foreach (string f in Directory.GetFiles(folder)) T.Check(File.ReadAllText(f).IndexOf("PC-1", StringComparison.OrdinalIgnoreCase) < 0, "lists: the device is in no list any more");
                T.Check(c.Load("Contoso", OverviewKinds.Agents, now, out at).Count == 1 && c.Load("Fabrikam", OverviewKinds.Agents, now, out at).Count == 1, "lists: the other devices stay");
                T.Eq(0, LocalData.Plan("", null, null, null, c).ListRows, "lists: no name, no rows");

                c.Save("Woodgrove Bank", OverviewKinds.Agents, V312SecACustomerTests.Rows("PC-9"), now);
                List<string> here = new List<string>(new string[] { "contoso", "Woodgrove Bank" });
                T.Eq(1, LocalData.Tidy(root, here, now), "lists: the list of a customer that is not here any more goes");
                T.Check(c.Load("Contoso", OverviewKinds.Agents, now, out at) != null && c.Load("Fabrikam", OverviewKinds.Agents, now, out at) == null, "lists: those of the customers here stay");
                T.Eq(0, LocalData.Tidy(root, now), "lists: without the customers only the age counts");
                foreach (string f in Directory.GetFiles(folder)) File.SetLastWriteTimeUtc(f, now.AddDays(-8));
                LocalData.Tidy(root, here, now);
                T.Eq(0, Directory.GetFiles(folder).Length, "lists: a list older than 7 days is deleted");

                c.Save("Contoso", OverviewKinds.Agents, V312SecACustomerTests.Rows("PC-1"), now);
                CustomerLocal.ClearFiles(root, "Contoso");
                T.Eq(0, Directory.GetFiles(folder).Length, "lists: Remove customer deletes its lists");
                T.Check(File.ReadAllText(Path.Combine("src", "Ui.Offboard.cs")).Contains("CustomerLocal.ClearFiles(LocalData.Root, name)"), "lists: and the window calls it");
            }
            finally { Directory.Delete(root, true); }
        }
    }
}
