namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    public static class NarrowTests
    {
        static readonly DateTime Now = new DateTime(2026, 11, 20, 12, 0, 0, DateTimeKind.Utc);
        static readonly DateTime TodayStart = new DateTime(2026, 11, 20, 0, 0, 0, DateTimeKind.Utc);

        public static void Run()
        {
            Fold();
            HeaderBadge();
            DeviceColumns();
            AgentColumn();
            Columns();
            ChipRows();
            Counting();
            Repeats();
            FiltersAndLoader();
            RowAccessory();
        }

        // Back, Forward, Overview stay; Watch, Open, Devices may fold; Settings and Help stay. More takes 70.
        static readonly int[] HeadW = { 40, 40, 100, 80, 80, 100, 90, 50 };
        static readonly int[] HeadOrder = { 3, 4, 5 };
        static readonly int[] Badge = { 130, 50, 38 };

        static int Taken(NarrowFit.HeaderPlan p)
        {
            int b = p.Badge >= 0 && p.Badge <= 2 ? Badge[p.Badge] : 0;
            return b + NarrowFit.Used(HeadW, p.Hidden, 70);
        }

        static void HeaderBadge()
        {
            // The room from the end of the title to the edge, as windows of 1280, 1100, 980, 900, 760 and 600 px give it.
            int[] rooms = { 1100, 920, 800, 720, 580, 420, 380, 300 };
            int last = -1, folded = 0;
            foreach (int room in rooms)
            {
                NarrowFit.HeaderPlan p = NarrowFit.Header(HeadW, HeadOrder, 70, room, Badge);
                T.Check(Taken(p) <= room || p.Badge == 3 && NarrowFit.Used(HeadW, p.Hidden, 70) == 70 + 40 + 40 + 100 + 90 + 50, "header " + room + ": the badge and the buttons fit beside the title");
                T.Check(p.Badge >= last, "header " + room + ": the badge only gets shorter as the room shrinks");
                int f = 0;
                foreach (bool h in p.Hidden) if (h) f++;
                T.Check(f >= folded, "header " + room + ": buttons only fold as the room shrinks");
                T.Check(!p.Hidden[0] && !p.Hidden[1] && !p.Hidden[2] && !p.Hidden[6] && !p.Hidden[7], "header " + room + ": Back, Forward, Overview, Settings and Help stay");
                last = p.Badge;
                folded = f;
            }
            NarrowFit.HeaderPlan wide = NarrowFit.Header(HeadW, HeadOrder, 70, 1100, Badge);
            T.Eq(0, wide.Badge, "header: the full text when there is room");
            T.Eq(0, NarrowFit.Used(HeadW, wide.Hidden, 70) - 580, "header: nothing folds when there is room");
            NarrowFit.HeaderPlan fold = NarrowFit.Header(HeadW, HeadOrder, 70, 700, Badge);
            T.Check(fold.Badge == 0 && fold.Hidden[3] && !fold.Hidden[5], "header: buttons fold into More first, the badge keeps its text");
            // The smallest toolbar is 40 + 40 + 100 + 90 + 50 + 70 = 390.
            T.Eq(0, NarrowFit.Header(HeadW, HeadOrder, 70, 520, Badge).Badge, "header: full text while the folded toolbar fits beside it");
            T.Eq(1, NarrowFit.Header(HeadW, HeadOrder, 70, 519, Badge).Badge, "header: the number only when the full text does not fit");
            T.Eq(1, NarrowFit.Header(HeadW, HeadOrder, 70, 440, Badge).Badge, "header: the number only down to its own width");
            T.Eq(2, NarrowFit.Header(HeadW, HeadOrder, 70, 439, Badge).Badge, "header: the dot only below that");
            T.Eq(2, NarrowFit.Header(HeadW, HeadOrder, 70, 428, Badge).Badge, "header: the dot only down to its own width");
            NarrowFit.HeaderPlan none = NarrowFit.Header(HeadW, HeadOrder, 70, 427, Badge);
            T.Eq(3, none.Badge, "header: no badge at all rather than one that is covered");
            T.Check(none.Hidden[3] && none.Hidden[4] && none.Hidden[5], "header: everything that may fold is folded");
            NarrowFit.HeaderPlan nob = NarrowFit.Header(HeadW, HeadOrder, 70, 700, null);
            T.Eq(-1, nob.Badge, "header: no badge without a reference");
            bool[] old = NarrowFit.Hidden(HeadW, HeadOrder, 70, 700);
            for (int i = 0; i < old.Length; i++) T.Check(old[i] == nob.Hidden[i], "header: without a badge the buttons fold as before");
            T.Check(NarrowFit.Header(HeadW, HeadOrder, 70, 1100, new int[0]).Badge == -1, "header: an empty badge list is no badge");
            // In the window the dot sits on the mark and takes no room in the row, so the badge never goes.
            int[] onMark = { 130, 50, 0 };
            foreach (int room in new int[] { 1100, 520, 519, 440, 439, 300, 0 })
            {
                NarrowFit.HeaderPlan p = NarrowFit.Header(HeadW, HeadOrder, 70, room, onMark);
                T.Check(p.Badge >= 0 && p.Badge <= 2, "header " + room + ": the badge always shows in some form");
            }
            T.Eq(2, NarrowFit.Header(HeadW, HeadOrder, 70, 300, onMark).Badge, "header: the dot on the mark in the narrowest window");
        }

        // The columns of the recent devices list, as the window has them at 100 %.
        static ColumnFit.Spec[] DeviceSpecs()
        {
            return new ColumnFit.Spec[]
            {
                new ColumnFit.Spec(120, 150, 1, 0, 1), // 0 Device
                new ColumnFit.Spec(120, 220, 1, 0, 2), // 1 State
                new ColumnFit.Spec(80, 120, 2, 5, 0),  // 2 Customer
                new ColumnFit.Spec(90, 130, 2, 6, 0),  // 3 Source
                new ColumnFit.Spec(200, 230, 1, 0, 3), // 4 Profile or task sequence
                new ColumnFit.Spec(110, 180, 2, 7, 1), // 5 User
                new ColumnFit.Spec(70, 104, 2, 4, 0),  // 6 Agent
                new ColumnFit.Spec(126, 126, 3, 3, 0), // 7 Serial number
                new ColumnFit.Spec(80, 160, 3, 1, 1),  // 8 Note
                new ColumnFit.Spec(90, 110, 2, 8, 0),  // 9 Last seen
                new ColumnFit.Spec(70, 70, 3, 2, 0),   // 10 Pinned
            };
        }

        static void DeviceColumns()
        {
            ColumnFit.Spec[] c = DeviceSpecs();
            int[] rooms = { 2400, 1700, 1340, 1040, 900, 700, 500 };
            int lastHidden = 0;
            foreach (int room in rooms)
            {
                ColumnFit.Plan p = ColumnFit.Fit(c, room);
                int sum = 0, hidden = 0;
                for (int i = 0; i < c.Length; i++)
                {
                    if (p.Hidden[i]) { hidden++; T.Eq(0, p.Widths[i], "columns " + room + ": a hidden column has no width"); continue; }
                    sum += p.Widths[i];
                    T.Check(p.Widths[i] >= c[i].Min, "columns " + room + ": column " + i + " not under its minimum");
                }
                int need = 0;
                for (int i = 0; i < c.Length; i++) if (!p.Hidden[i] && c[i].HideOrder == 0) need += c[i].Pref;
                if (need <= room) T.Check(p.Widths[0] >= 150 && p.Widths[1] >= 220 && p.Widths[4] >= 230, "columns " + room + ": Device, State and Profile get their width when there is room for them");
                T.Check(sum <= room || hidden == 8, "columns " + room + ": the columns fit, or only the ones that never hide are left");
                T.Check(sum >= room || hidden == 8, "columns " + room + ": the whole width is used");
                T.Check(hidden >= lastHidden, "columns " + room + ": columns only hide as the room shrinks");
                lastHidden = hidden;
                T.Check(!p.Hidden[0] && !p.Hidden[1] && !p.Hidden[4], "columns " + room + ": Device, State and Profile never hide");
            }
            ColumnFit.Plan wide = ColumnFit.Fit(c, 1700);
            foreach (bool h in wide.Hidden) T.Check(!h, "columns: nothing hides in a wide list");
            T.Check(wide.Widths[4] > 230 && wide.Widths[1] > 220 && wide.Widths[7] == 126, "columns: the extra width goes to Profile and State, not to Serial number");
            // 1100 px window: the grid has about 1040.
            ColumnFit.Plan mid = ColumnFit.Fit(c, 1040);
            T.Check(mid.Hidden[8] && mid.Hidden[10] && mid.Hidden[7], "columns: Note, Pinned and Serial number hide first");
            T.Check(!mid.Hidden[6] && !mid.Hidden[2], "columns: Agent and Customer stay at 1040");
            T.Eq(230, mid.Widths[4], "columns: Profile keeps its width instead of being cut");
            ColumnFit.Plan order = ColumnFit.Fit(c, 1300);
            T.Check(order.Hidden[8] && !order.Hidden[10] && !order.Hidden[7], "columns: Note goes first");
            // Where even the columns that never hide do not fit, they keep their minimum and the list scrolls.
            ColumnFit.Plan tiny = ColumnFit.Fit(c, 300);
            T.Check(tiny.Widths[0] >= 120 && tiny.Widths[4] >= 200, "columns: never under the minimum, the list scrolls");
            // A width the user dragged stays, and that column does not hide.
            ColumnFit.Spec[] d = DeviceSpecs();
            d[8].Fixed = 300;
            ColumnFit.Plan kept = ColumnFit.Fit(d, 1700);
            T.Eq(300, kept.Widths[8], "columns: a dragged width is kept");
            ColumnFit.Plan keptNarrow = ColumnFit.Fit(d, 1100);
            T.Check(!keptNarrow.Hidden[8] && keptNarrow.Widths[8] == 300, "columns: a dragged column does not hide");
        }

        static void AgentColumn()
        {
            T.Eq("2.8.1", AgentVersions.Cell("2.8.1", "2.8.1"), "agent column: the version");
            T.Eq("2.8.0 \u00b7 older", AgentVersions.Cell("2.8.0", "2.8.1"), "agent column: older than published");
            T.Eq("2.9.0", AgentVersions.Cell("2.9.0", "2.8.1"), "agent column: newer is not marked");
            T.Eq("2.8.0", AgentVersions.Cell("2.8.0", null), "agent column: nothing published, no marker");
            T.Eq("", AgentVersions.Cell(null, "2.8.1"), "agent column: blank without the agent");
            T.Check(string.CompareOrdinal(AgentVersions.SortKey("2.10.0"), AgentVersions.SortKey("2.9.3")) > 0, "agent column: sorts by number");
            RecentDevice r = new RecentDevice();
            r.Source = RecentSources.Agent;
            r.Device = "CONTOSO-LT0433";
            r.Id = "sessions/contoso-lt0433.json.gz";
            r.AgentVersion = "2.8.1";
            RecentDevice back = RecentStore.Parse(RecentStore.Format(r));
            T.Eq("2.8.1", back.AgentVersion, "agent column: the recent list keeps the version");
            T.Eq(12, RecentStore.Format(r).Split('\t').Length, "agent column: the version is a twelfth field");
            T.Eq("", RecentStore.Parse(RecentStore.Format(r).Substring(0, RecentStore.Format(r).LastIndexOf('\t'))).AgentVersion, "agent column: a line from an older viewer reads");
            r.AgentVersion = "x\u2028y";
            T.Eq("", RecentStore.Parse(RecentStore.Format(r)).AgentVersion, "agent column: only a version is kept");
            r.Source = RecentSources.Intune;
            r.AgentVersion = "2.8.1";
            T.Eq("", RecentStore.Parse(RecentStore.Format(r)).AgentVersion, "agent column: blank for Intune");
            T.Eq("2.8.1", FoundDevice.Of(back).AgentVersion, "agent column: the found device has it");
        }

        static void ChipRows()
        {
            int[] nat = { 230, 134, 134, 134 };
            int[] min = { 160, 82, 82, 82 };
            NarrowFit.ChipPlan a = NarrowFit.Chips(nat, min, 200, 900);
            T.Eq(1, a.RowCount, "chips: one row when the natural widths fit");
            T.Eq(230, a.Widths[0], "chips: natural width kept");
            NarrowFit.ChipPlan b = NarrowFit.Chips(nat, min, 200, 650);
            int sum = 0;
            for (int i = 0; i < 5; i++) sum += b.Widths[i];
            T.Eq(1, b.RowCount, "chips: still one row when they can shrink");
            T.Check(sum <= 650 && sum >= 649, "chips: shrunk to the room");
            T.Eq(200, b.Widths[4], "chips: the support box does not shrink");
            T.Check(b.Widths[0] >= 160 && b.Widths[1] >= 82 && b.Widths[0] < 230, "chips: shrunk, not under the minimum");
            NarrowFit.ChipPlan c = NarrowFit.Chips(nat, min, 200, 500);
            T.Eq(2, c.RowCount, "chips: the support box goes to a row of its own");
            T.Eq(1, c.Rows[4], "chips: the support box is in the second row");
            T.Eq(0, c.Rows[3], "chips: the chips stay in the first row");
            NarrowFit.ChipPlan d = NarrowFit.Chips(nat, min, 200, 300);
            T.Eq(3, d.RowCount, "chips: the chips wrap too when their minimums do not fit");
            T.Eq(0, d.Rows[0], "chips: first chip in the first row");
            T.Eq(1, d.Rows[2], "chips: second row starts when the minimums no longer fit");
            T.Eq(2, d.Rows[4], "chips: the support box comes last");
            for (int i = 0; i < 4; i++) T.Check(d.Widths[i] <= 300, "chips: a wrapped chip fits its row");
        }

        static void Fold()
        {
            int[] w = { 40, 40, 100, 80, 80, 80 };
            int[] order = { 5, 4, 3 };
            bool[] none = NarrowFit.Hidden(w, order, 70, 500);
            T.Check(!none[3] && !none[4] && !none[5], "fit: nothing folds when all fit");
            bool[] one = NarrowFit.Hidden(w, order, 70, 415);
            T.Check(one[5] && !one[4] && !one[3], "fit: the first in the fold order goes first, and More takes room");
            bool[] two = NarrowFit.Hidden(w, order, 70, 330);
            T.Check(two[5] && two[4] && !two[3], "fit: more fold as the room shrinks");
            bool[] all = NarrowFit.Hidden(w, order, 70, 100);
            T.Check(all[3] && all[4] && all[5] && !all[0] && !all[2], "fit: items outside the order always stay");
            T.Eq(1040, NarrowFit.Capped(1200, 1040), "fit: a dialog is cut to the screen");
            T.Eq(700, NarrowFit.Capped(700, 1040), "fit: a small dialog stays");
            T.Eq(240, NarrowFit.Inside(500, 800, 0, 1040), "fit: a window past the edge moves back");
            T.Eq(0, NarrowFit.Inside(-30, 800, 0, 1040), "fit: a window before the edge moves in");
        }

        static void Columns()
        {
            T.Check(!NarrowFit.TwoColumns(700, 400, 14, 56), "overview: one column when narrow");
            T.Check(!NarrowFit.TwoColumns(900, 400, 14, 56), "overview: one column when the right column would be under the minimum");
            T.Check(NarrowFit.TwoColumns(1000, 400, 14, 56), "overview: two columns when there is room");
        }

        static OverviewDevice Run(string customer, string kind, string device, double daysAgo, State st, string key)
        {
            OverviewDevice o = new OverviewDevice();
            o.Customer = customer;
            o.Kind = kind;
            RemoteDeployment d = new RemoteDeployment();
            d.Key = key;
            d.Device = device;
            d.User = "Autopilot";
            d.State = st;
            d.StartUtc = Now.AddDays(-daysAgo);
            d.LastUtc = Now.AddDays(-daysAgo).AddMinutes(40);
            o.D = d;
            return o;
        }

        static OverviewSnapshot Snap(params OverviewDevice[] runs)
        {
            OverviewSnapshot s = new OverviewSnapshot();
            s.Runs.AddRange(runs);
            return s;
        }

        static void Counting()
        {
            OverviewSnapshot s = Snap(
                Run("Contoso", OverviewKinds.Agents, "CONTOSO-PC01", 0.1, State.Succeeded, "a1"),
                Run("Contoso", OverviewKinds.Agents, "CONTOSO-PC02", 2, State.Failed, "a2"),
                Run("Contoso", OverviewKinds.Agents, "CONTOSO-PC02", 20, State.Succeeded, "a3"),
                Run("Contoso", OverviewKinds.Agents, "contoso-pc03", 29, State.Succeeded, "a4"),
                Run("Contoso", OverviewKinds.Agents, "CONTOSO-PC03", 200, State.Succeeded, "a5"));
            DeployCounts c = OverviewCounts.Build(s, new OverviewFilter(), Now, TodayStart);
            T.Eq(1, c.Find(DeployCounts.Today).Runs, "counts: one run today");
            T.Eq(2, c.Find(DeployCounts.Week).Runs, "counts: two runs in 7 days");
            T.Eq(4, c.Find(DeployCounts.Month).Runs, "counts: four runs in 30 days");
            T.Eq(5, c.Find(DeployCounts.All).Runs, "counts: five runs in all");
            T.Eq(3, c.Find(DeployCounts.All).Devices, "counts: three devices, names compared without case");
            T.Eq(3, c.Find(DeployCounts.Month).Devices, "counts: four runs, but the same device twice is one device");
            T.Eq("5 deployments on 3 devices", c.Find(DeployCounts.All).Summary, "counts: summary text");
            T.Eq("1 deployment on 1 device", c.Find(DeployCounts.Today).Summary, "counts: summary text, singular");
            T.Eq(1, c.Find(DeployCounts.Today).Rows.Count, "counts: the rows are the runs behind the number");

            T.Eq(0, OverviewCounts.Build(new OverviewSnapshot(), null, Now, TodayStart).Find(DeployCounts.All).Runs, "counts: nothing read gives zero");
        }

        static void Repeats()
        {
            OverviewSnapshot s = Snap(
                Run("Contoso", OverviewKinds.Agents, "CONTOSO-PC01", 1, State.Failed, "a1"),
                Run("Contoso", OverviewKinds.Agents, "CONTOSO-PC01", 9, State.Succeeded, "a2"),
                Run("Contoso", OverviewKinds.Agents, "CONTOSO-PC01", 40, State.Failed, "a3"),
                Run("Contoso", OverviewKinds.Sccm, "CONTOSO-PC02", 3, State.Succeeded, "s1"),
                Run("Contoso", OverviewKinds.Sccm, "CONTOSO-PC02", 5, State.Failed, "s2"),
                Run("Fabrikam", OverviewKinds.Agents, "CONTOSO-PC02", 6, State.Succeeded, "f1"),
                Run("Fabrikam", OverviewKinds.Agents, "FAB-LT01", 7, State.Succeeded, "f2"));
            DeployCounts c = OverviewCounts.Build(s, new OverviewFilter(), Now, TodayStart);
            T.Eq(2, c.Repeats.Count, "repeats: two devices were deployed more than once");
            T.Eq("CONTOSO-PC01", c.Repeats[0].Device, "repeats: most times first");
            T.Eq(3, c.Repeats[0].Times, "repeats: three times");
            T.Eq(State.Failed, c.Repeats[0].Last.D.State, "repeats: the last result is the newest run's");
            T.Eq(2, c.Repeats[1].Times, "repeats: a device of another customer with the same name is not the same device");
            T.Eq(2, c.RepeatDevices, "repeats: count of devices");
        }

        static void FiltersAndLoader()
        {
            OverviewSnapshot s = Snap(
                Run("Contoso", OverviewKinds.Agents, "CONTOSO-PC01", 1, State.Succeeded, "a1"),
                Run("Contoso", OverviewKinds.Sccm, "CONTOSO-PC01", 2, State.Succeeded, "s1"),
                Run("Fabrikam", OverviewKinds.Agents, "FAB-LT01", 3, State.Succeeded, "f1"));
            OverviewFilter f = new OverviewFilter();
            f.Customer = "contoso";
            T.Eq(2, OverviewCounts.Build(s, f, Now, TodayStart).Find(DeployCounts.All).Runs, "filter: one customer");
            f.Side = DeviceSides.Sccm;
            T.Eq(1, OverviewCounts.Build(s, f, Now, TodayStart).Find(DeployCounts.All).Runs, "filter: one customer and the SCCM side");
            f.Customer = null;
            f.Side = DeviceSides.Both;
            T.Eq(3, OverviewCounts.Build(s, f, Now, TodayStart).Find(DeployCounts.All).Runs, "filter: all customers, both sides");
            T.Eq(1, OverviewCounts.Build(s, f, Now, TodayStart).Repeats.Count, "filter: the same device on both sides counts as deployed twice");

            // A snapshot made without runs counts its devices.
            OverviewSnapshot old = new OverviewSnapshot();
            old.Devices.Add(Run("Contoso", OverviewKinds.Agents, "CONTOSO-PC09", 1, State.Succeeded, "x"));
            T.Eq(1, OverviewCounts.Build(old, null, Now, TodayStart).Find(DeployCounts.All).Runs, "snapshot without runs: devices are counted");

            // The loader reads every run when the source can, and keeps the sessions of the week.
            OverviewSnapshot demo = new OverviewLoader(OverviewDemo.Sources(DateTime.UtcNow)).Read(DateTime.UtcNow, true);
            OverviewData d = OverviewModel.Build(demo, new OverviewFilter(), DateTime.UtcNow, DateTime.Today.ToUniversalTime(), null);
            T.Check(d.Counts.Find(DeployCounts.All).Runs > d.Counts.Find(DeployCounts.Week).Runs, "demo: older runs are counted in All");
            T.Check(d.Counts.Repeats.Count > 0, "demo: some devices were deployed more than once");
        }

        // A settings row puts its buttons under the text once the text beside them would be too narrow to read.
        static void RowAccessory()
        {
            const int min = 200;
            // Customers > Saved connections: three buttons, about 470 px with margins.
            T.Check(!NarrowFit.AccessoryUnder(700, 470, false, min), "row: three buttons stay beside the text in a wide dialog");
            T.Check(NarrowFit.AccessoryUnder(540, 470, false, min), "row: three buttons go under the text in the narrowest dialog");
            T.Check(NarrowFit.AccessoryUnder(669, 470, false, min) && !NarrowFit.AccessoryUnder(670, 470, false, min), "row: the text keeps at least 200 px beside the buttons");
            // A switch (96 px and margins) stays beside the text in every dialog TrackVice opens, down to 620 px wide.
            foreach (int room in new int[] { 540, 700, 1100 })
                T.Check(!NarrowFit.AccessoryUnder(room, 128, false, min), "row " + room + ": a switch stays beside the text");
            // Rows that asked for it before still go under once the control takes more than half the room.
            T.Check(NarrowFit.AccessoryUnder(700, 360, true, min) && !NarrowFit.AccessoryUnder(700, 360, false, min), "row: a wide field goes under when the row asks for it");
            T.Check(!NarrowFit.AccessoryUnder(700, 0, true, min) && !NarrowFit.AccessoryUnder(0, 128, true, min), "row: no control, or no room, never goes under");
            // Once under, the text has the whole row, so it is never narrower than it was beside the control.
            for (int room = 300; room <= 1200; room += 50)
                for (int acc = 60; acc <= 600; acc += 60)
                    if (NarrowFit.AccessoryUnder(room, acc, false, min)) T.Check(room - 16 >= room - acc, "row " + room + "/" + acc + ": under gives the text more room");
        }
    }
}
