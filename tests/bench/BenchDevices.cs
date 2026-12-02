namespace TrackVice.Bench
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Globalization;
    using System.Reflection;
    using System.Windows.Forms;

    // 2,000 devices in the list of devices with the agent.
    public sealed class BenchCatalog : IRemoteCatalog
    {
        readonly int count;
        public BenchCatalog(int n) { count = n; }
        public string Title { get { return "Bench"; } }
        public string Source { get { return "Bench storage"; } }
        public int RefreshSeconds { get { return 3600; } }
        public IRemoteFeed Open(RemoteDeployment d) { return null; }

        public List<RemoteDeployment> List(DateTime sinceUtc)
        {
            List<RemoteDeployment> l = new List<RemoteDeployment>();
            DateTime now = DateTime.UtcNow;
            for (int k = 0; k < count; k++)
            {
                RemoteDeployment d = new RemoteDeployment();
                d.Key = "sessions/pc-" + k + ".json.gz";
                d.Device = "CONTOSO-PC" + k.ToString("0000", CultureInfo.InvariantCulture);
                d.User = "user" + k + "@contoso.com";
                d.Profile = "Contoso standard " + (k % 7);
                d.State = k % 13 == 0 ? State.Failed : k % 5 == 0 ? State.Installing : State.Succeeded;
                d.StateText = k % 13 == 0 ? "Failed" : k % 5 == 0 ? "12 of 30 done" : "Done";
                d.StartUtc = now.AddMinutes(-k);
                d.LastUtc = now.AddMinutes(-k / 2);
                d.Serial = "SN" + k;
                d.Version = "2.2." + (k % 2);
                l.Add(d);
            }
            return l;
        }
    }

    public static class BenchDevices
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        public static void Run(Action<string, int, Action> time)
        {
            RemoteDialog d = new RemoteDialog(RemoteDialog.Agents, Theme.Light(), new BenchCatalog(2000), null, false);
            Stopwatch w = Stopwatch.StartNew();
            d.Show();
            object table = d.GetType().GetField("table", Any).GetValue(d);
            DataGridView grid = (DataGridView)table.GetType().GetField("Grid").GetValue(table);
            while (grid.RowCount < 2000 && w.ElapsedMilliseconds < 60000) { Application.DoEvents(); System.Threading.Thread.Sleep(5); }
            Console.WriteLine("devices: shown with 2000 rows in " + w.ElapsedMilliseconds + " ms");
            TextBox search = (TextBox)d.GetType().GetField("search", Any).GetValue(d);
            string[] typed = { "C", "CO", "CON", "CONT", "CONTOSO-PC1", "CONTOSO-PC12" };
            time("devices: type 6 letters (each keystroke)", 1, delegate
            {
                foreach (string t in typed) { search.Text = t; Application.DoEvents(); }
                Stopwatch q = Stopwatch.StartNew();
                while (q.ElapsedMilliseconds < 400) { Application.DoEvents(); System.Threading.Thread.Sleep(5); }
                grid.Refresh();
            });
            time("devices: clear search + paint", 1, delegate { search.Text = ""; Stopwatch q = Stopwatch.StartNew(); while (q.ElapsedMilliseconds < 400) { Application.DoEvents(); System.Threading.Thread.Sleep(5); } grid.Refresh(); });
            MethodInfo click = typeof(DataGridView).GetMethod("OnColumnHeaderMouseClick", Any);
            time("devices: sort by a column + paint", 4, delegate { click.Invoke(grid, new object[] { new DataGridViewCellMouseEventArgs(0, -1, 5, 5, new MouseEventArgs(MouseButtons.Left, 1, 5, 5, 0)) }); grid.Refresh(); });
            time("devices: resize + paint", 4, delegate { d.Width = d.Width == 1180 ? 1000 : 1180; d.Refresh(); });
            time("devices: scroll 30 rows + paint", 20, delegate { grid.FirstDisplayedScrollingRowIndex = (grid.FirstDisplayedScrollingRowIndex + 30) % 1900; grid.Refresh(); });
            time("devices: refresh (new list, same devices)", 2, delegate { d.GetType().GetField("all", Any).SetValue(d, new BenchCatalog(2000).List(DateTime.UtcNow)); d.GetType().GetMethod("Bind", Any).Invoke(d, null); grid.Refresh(); });
            d.Close();
        }
    }
}
