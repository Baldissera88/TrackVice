namespace TrackVice.Bench
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Drawing;
    using System.Globalization;
    using System.IO;
    using System.Reflection;
    using System.Windows.Forms;

    // Speed benches of the viewer, run under a display (xvfb-run on Linux):
    //   mono UiBench.exe home            50 customers and a 5 MB history.json for the user in HOME / LOCALAPPDATA
    //   mono UiBench.exe session <file> [items] [events]  a session with 2,000 items and 50,000 events unless given
    //   mono UiBench.exe ui <file>       opens the session in the main window and times what a user does with it
    public static class BenchMain
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        [STAThread]
        public static int Main(string[] args)
        {
            AppDomain.CurrentDomain.SetData("REGEX_DEFAULT_MATCH_TIMEOUT", TimeSpan.FromSeconds(2));
            if (args.Length >= 1 && args[0] == "home") return Home();
            if (args.Length >= 2 && args[0] == "session")
            {
                Stopwatch w = Stopwatch.StartNew();
                int items = args.Length > 2 ? int.Parse(args[2], CultureInfo.InvariantCulture) : 2000;
                int events = args.Length > 3 ? int.Parse(args[3], CultureInfo.InvariantCulture) : 50000;
                Session s = BenchData.BigSession(items, events, DateTime.UtcNow);
                s.Save(args[1]);
                Console.WriteLine("session written in " + w.ElapsedMilliseconds + " ms, " + new FileInfo(args[1]).Length / 1024 + " KB");
                return 0;
            }
            if (args.Length >= 2 && args[0] == "load")
            {
                Stopwatch w = Stopwatch.StartNew();
                Session s = Session.Load(args[1]);
                Console.WriteLine("Session.Load " + w.ElapsedMilliseconds + " ms, items " + s.Items.Count + ", events " + s.Events.Count);
                w.Restart();
                Tracker t = new Tracker(s);
                Console.WriteLine("Tracker " + w.ElapsedMilliseconds + " ms " + (t != null));
                return 0;
            }
            if (args.Length >= 2 && args[0] == "mem") return Mem(args[1]);
            if (args.Length >= 2 && args[0] == "ui") return Ui(args[1], args.Length > 2 ? args[2] : "all");
            Console.WriteLine("home | session <file> | ui <file>");
            return 1;
        }

        static long Heap()
        {
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            return GC.GetTotalMemory(true) / 1024 / 1024;
        }

        // Memory after each step of opening a session.
        static int Mem(string file)
        {
            Console.WriteLine("start " + Heap() + " MB");
            Session s = Session.Load(file);
            Console.WriteLine("loaded " + Heap() + " MB");
            Engine e = Engine.ForFile(file);
            Console.WriteLine("engine " + Heap() + " MB " + (e != null) + " " + s.Items.Count);
            return 0;
        }

        static int Home()
        {
            CustomerBook b = CustomerUi.Book;
            for (int k = 0; k < 50; k++)
            {
                Customer c = new Customer();
                c.Name = "Customer " + k.ToString("00", CultureInfo.InvariantCulture);
                c.Tenant = Guid.NewGuid().ToString();
                c.GraphClientId = Guid.NewGuid().ToString();
                c.Notes = "Bench customer " + k;
                c.AgentLocation = "https://bench" + k + ".blob.core.windows.net/trackvice?sv=2022-11-02&sr=c&sp=rl&se=2027-12-31T00%3A00%3A00Z&sig=c2lnbmF0dXJlc2lnbmF0dXJl" + k;
                if (b.Find(c.Name) == null) b.Add(c);
            }
            b.Save();
            string hp = DeploymentHistory.DefaultPath;
            Directory.CreateDirectory(Path.GetDirectoryName(hp));
            File.WriteAllText(hp, BenchData.HistoryJson(5 * 1024 * 1024));
            Console.WriteLine("customers " + b.Count + ", history " + new FileInfo(hp).Length / 1024 + " KB at " + hp);
            return 0;
        }

        static object F(object o, string name)
        {
            for (Type t = o.GetType(); t != null; t = t.BaseType)
            {
                FieldInfo f = t.GetField(name, Any);
                if (f != null) return f.GetValue(o);
            }
            throw new MissingFieldException(name);
        }

        static void SetF(object o, string name, object v)
        {
            for (Type t = o.GetType(); t != null; t = t.BaseType)
            {
                FieldInfo f = t.GetField(name, Any);
                if (f != null) { f.SetValue(o, v); return; }
            }
            throw new MissingFieldException(name);
        }

        static object M(object o, string name, params object[] a)
        {
            for (Type t = o.GetType(); t != null; t = t.BaseType)
            {
                foreach (MethodInfo m in t.GetMethods(Any))
                    if (m.Name == name && m.GetParameters().Length == a.Length) return m.Invoke(o, a);
            }
            throw new MissingMethodException(name);
        }

        static void Pump()
        {
            for (int k = 0; k < 5; k++) Application.DoEvents();
        }

        static readonly List<string> results = new List<string>();

        static void Time(string what, int times, Action a)
        {
            a();
            Pump();
            Stopwatch w = Stopwatch.StartNew();
            for (int k = 0; k < times; k++) a();
            double ms = w.Elapsed.TotalMilliseconds / times;
            string line = what.PadRight(46) + ms.ToString("0.00", CultureInfo.InvariantCulture).PadLeft(10) + " ms";
            results.Add(line);
            Console.WriteLine(line);
        }

        // CPU time the process uses in 5 s of doing nothing, with the message loop running.
        static void Idle(Form f, string what, int unused)
        {
            Pump();
            Process p = Process.GetCurrentProcess();
            TimeSpan c0 = p.TotalProcessorTime;
            Stopwatch w = Stopwatch.StartNew();
            while (w.ElapsedMilliseconds < 5000) { Application.DoEvents(); System.Threading.Thread.Sleep(20); }
            p.Refresh();
            double ms = (p.TotalProcessorTime - c0).TotalMilliseconds;
            string line = ("idle CPU: " + what).PadRight(46) + ms.ToString("0", CultureInfo.InvariantCulture).PadLeft(10) + " ms per 5 s";
            results.Add(line);
            Console.WriteLine(line);
        }

        static int Ui(string file, string only)
        {
            Application.EnableVisualStyles();
            Fonts.Init();
            StartOptions o = new StartOptions();
            o.File = file;
            o.Size = new Size(1400, 900);
            o.Shot = null;
            MainForm f = new MainForm(o);
            Timer go = new Timer();
            go.Interval = 300;
            int waited = 0;
            go.Tick += delegate
            {
                waited++;
                if (!(bool)F(f, "loadedOnce") && waited < 200) return;
                go.Stop();
                try { Run(f, only); }
                catch (Exception ex) { Console.WriteLine("bench failed: " + ex); }
                f.Close();
            };
            f.Shown += delegate { go.Start(); };
            Application.Run(f);
            return 0;
        }

        static void Run(MainForm f, string only)
        {
            Control list = (Control)F(f, "list");
            TabStrip tabs = (TabStrip)F(f, "tabs");
            TextBox search = (TextBox)F(f, "search");
            TextBox tlSearch = (TextBox)F(f, "tlSearch");
            object engine = F(f, "engine");
            Session s = (Session)engine.GetType().GetField("S").GetValue(engine);
            Console.WriteLine("items " + s.Items.Count + ", events " + s.Events.Count + ", heap " + Heap() + " MB");
            bool all = only == "all";

            if (all || only == "model")
            {
                Time("model: CountActive+Count(Failed)", 20, delegate { int n = s.CountActive + s.Count(State.Failed) + s.CountComplete; if (n < 0) throw new Exception(); });
                Time("model: OrderedPhases + phase states", 20, delegate { foreach (Phase p in s.OrderedPhases) { State x = p.State; double y = p.Progress; if (y < -1 || x == (State)(-9)) throw new Exception(); } });
            }
            if (all || only == "bind")
            {
                Time("Bind (full rebind, nothing changed)", 10, delegate { M(f, "Bind"); });
                Time("Bind + paint", 10, delegate { M(f, "Bind"); f.Refresh(); });
            }
            if (all || only == "bindparts")
            {
                Time("bind part: RefreshExpectedApps", 5, delegate { M(f, "RefreshExpectedApps"); });
                Time("bind part: BindReference", 5, delegate { M(f, "BindReference"); });
                Time("bind part: ShowHeaderDevice", 5, delegate { M(f, "ShowHeaderDevice", s); });
                Time("bind part: OverallProgress.Fraction", 5, delegate { OverallProgress.Fraction(s, DateTime.UtcNow, (ExpectedTimes)F(f, "expected")); });
                Time("bind part: BindSupport", 5, delegate { M(f, "BindSupport"); });
                Time("bind part: RefreshEstimate", 5, delegate { M(f, "RefreshEstimate"); });
                Time("bind part: s.Kind/FirstUtc/counts", 5, delegate { string k = s.Kind; DateTime? x = s.FirstUtc; int n = s.CountActive + s.CountComplete + s.Count(State.Failed) + s.Count(State.Pending); if (k == null && x == null && n < 0) throw new Exception(); });
                Time("bind part: list.SetData", 5, delegate { ((ItemList)list).SetData(s.OrderedPhases, null); });
                Time("bind part: rail.SetData", 5, delegate { ((PhaseRail)F(f, "rail")).SetData(new List<Phase>(s.OrderedPhases), null); });
                Time("bind part: findings.SetRows", 5, delegate { ((Table<Finding>)F(f, "findings")).SetRows(new List<Finding>(s.Findings)); });
                Time("bind part: ShowSelection(false)", 5, delegate { M(f, "ShowSelection", false); });
                Time("bind part: UpdateStatusRight", 5, delegate { M(f, "UpdateStatusRight"); });
                Time("bind part: UpdateRecent", 5, delegate { M(f, "UpdateRecent"); });
                Time("bind part: BindTimeline(false)", 5, delegate { M(f, "BindTimeline", false); });
                Time("bind part: Elapsed", 5, delegate { M(f, "Elapsed"); });
            }
            if (all || only == "list")
            {
                tabs.Selected = 0; Pump();
                Time("list: paint", 20, delegate { list.Refresh(); });
                MethodInfo wheel = typeof(Control).GetMethod("OnMouseWheel", Any);
                Time("list: wheel 1 notch + paint", 40, delegate { wheel.Invoke(list, new object[] { new MouseEventArgs(MouseButtons.None, 0, 10, 10, -120) }); list.Refresh(); });
                MethodInfo move = typeof(Control).GetMethod("OnMouseMove", Any);
                int my = 0;
                Time("list: mouse move (hover)", 200, delegate { my = (my + 7) % 800; move.Invoke(list, new object[] { new MouseEventArgs(MouseButtons.None, 0, 200, my, 0) }); });
                Time("list: Rebuild", 10, delegate { M(list, "Rebuild"); });
                Time("list: select next (key down)", 30, delegate { M(f, "ProcessCmdKey", new object[] { new Message(), Keys.Down }); });
            }
            if (all || only == "filter")
            {
                tabs.Selected = 0; Pump();
                Time("filter: ApplyFilter 'App 1' + paint", 5, delegate { search.Text = "App 1"; ((Timer)F(f, "searchTimer")).Stop(); M(f, "ApplyFilter"); f.Refresh(); });
                Time("filter: ApplyFilter '' + paint", 5, delegate { search.Text = ""; ((Timer)F(f, "searchTimer")).Stop(); M(f, "ApplyFilter"); f.Refresh(); });
                Time("filter: one keystroke (TextChanged)", 50, delegate { search.Text = search.Text == "a" ? "" : "a"; });
                ((Timer)F(f, "searchTimer")).Stop();
                search.Text = ""; M(f, "ApplyFilter");
            }
            if (only == "grid")
            {
                Table<TEvent> tl = (Table<TEvent>)F(f, "timeline");
                tabs.Selected = 1; M(f, "ShowView"); Pump();
                List<TEvent> evs = new List<TEvent>(s.Events);
                Time("grid: Rows.Clear()", 1, delegate { tl.Grid.Rows.Clear(); });
                Time("grid: RowCount = 50000 from 0", 1, delegate { tl.Grid.Rows.Clear(); tl.Grid.RowCount = evs.Count; });
                Time("grid: RowCount += 10", 3, delegate { tl.Grid.RowCount = tl.Grid.RowCount + 10; });
                Time("grid: SetRows same 50000", 2, delegate { tl.SetRows(new List<TEvent>(evs)); });
                Time("grid: BindTimeline(force)", 2, delegate { M(f, "BindTimeline", true); });
            }
            if (all || only == "tabs")
            {
                Time("tab: Timeline (switch + paint)", 5, delegate { tabs.Selected = 1; M(f, "ShowView"); f.Refresh(); tabs.Selected = 0; M(f, "ShowView"); });
                Time("tab: Gantt (switch + paint)", 5, delegate { tabs.Selected = 2; M(f, "ShowView"); f.Refresh(); tabs.Selected = 0; M(f, "ShowView"); });
                Time("tab: Findings (switch + paint)", 5, delegate { tabs.Selected = 3; M(f, "ShowView"); f.Refresh(); tabs.Selected = 0; M(f, "ShowView"); });
                Time("tab: Progress (switch + paint)", 5, delegate { tabs.Selected = 0; M(f, "ShowView"); f.Refresh(); });
                tabs.Selected = 1; M(f, "ShowView"); Pump();
                Table<TEvent> tl = (Table<TEvent>)F(f, "timeline");
                Time("timeline: BindTimeline(force)", 5, delegate { M(f, "BindTimeline", true); });
                Time("timeline: scroll 30 rows + paint", 30, delegate { int i = tl.Grid.FirstDisplayedScrollingRowIndex; tl.Grid.FirstDisplayedScrollingRowIndex = (i + 30) % Math.Max(1, tl.Grid.RowCount - 40); tl.Grid.Refresh(); });
                Time("timeline: search 'number 4' + paint", 3, delegate { tlSearch.Text = "number 4"; ((Timer)F(f, "tlSearchTimer")).Stop(); M(f, "BindTimeline", true); f.Refresh(); });
                tlSearch.Text = ""; ((Timer)F(f, "tlSearchTimer")).Stop(); M(f, "BindTimeline", true);
                tabs.Selected = 2; M(f, "ShowView"); Pump();
                Control chart = (Control)typeof(GanttPage).GetField("Chart").GetValue(F(f, "gantt"));
                Time("gantt: paint", 10, delegate { chart.Refresh(); });
                Time("gantt: BindGantt", 10, delegate { M(f, "BindGantt"); });
                tabs.Selected = 0; M(f, "ShowView"); Pump();
            }
            if (all || only == "tick")
            {
                SetF(f, "watching", true);
                tabs.Selected = 0; M(f, "ShowView");
                Time("tick: Tick() watching, items running", 10, delegate { M(f, "Tick"); });
                Time("tick: Tick() + paint", 10, delegate { M(f, "Tick"); f.Refresh(); });
                SetF(f, "watching", false);
            }
            if (only == "idle")
            {
                int spins = 0;
                ((ItemList)list).SpinTick += delegate { spins++; };
                Form empty = new Form();
                empty.Show();
                Idle(empty, "an empty form (the loop itself)", 0);
                empty.Close();
                Action say = delegate { Console.WriteLine("   list spinner ticks " + spins + ", window " + f.WindowState); spins = 0; };
                spins = 0;
                Idle(f, "visible, Progress tab, not watching", 0); say();
                SetF(f, "watching", true);
                Idle(f, "visible, Progress tab, watching", 0); say();
                tabs.Selected = 1; M(f, "ShowView");
                Idle(f, "visible, Timeline tab, watching", 0); say();
                tabs.Selected = 0; M(f, "ShowView");
                f.WindowState = FormWindowState.Minimized;
                Idle(f, "minimized, watching", 0); say();
                SetF(f, "watching", false);
                Idle(f, "minimized, not watching", 0); say();
                f.Hide();
                Idle(f, "hidden, not watching", 0); say();
                f.Show();
                f.WindowState = FormWindowState.Normal;
            }
            if (all || only == "devices") BenchDevices.Run(Time);
            if (all || only == "resize")
            {
                Time("resize: 1400x900 <-> 1000x700 + paint", 6, delegate { f.Size = f.Width == 1400 ? new Size(1000, 700) : new Size(1400, 900); f.Refresh(); });
            }
            if (all || only == "gdi")
            {
                // Memory after many refreshes and ticks: what a long Watch session does to the window.
                SetF(f, "watching", true);
                for (int k = 0; k < 50; k++) { M(f, "Bind"); M(f, "Tick"); }
                Pump();
                GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
                long before = GC.GetTotalMemory(true);
                for (int k = 0; k < 500; k++) { M(f, "Bind"); M(f, "Tick"); if (k % 25 == 0) { f.Refresh(); Pump(); } }
                Pump();
                GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
                long after = GC.GetTotalMemory(true);
                Console.WriteLine("memory after 500 refreshes and ticks: " + ((after - before) / 1024) + " KB more (of " + (after / 1024 / 1024) + " MB)");
                SetF(f, "watching", false);
            }
        }
    }
}
