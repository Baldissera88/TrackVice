namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    // 3.1.6, Watch: one device has one percent, one count and one success rate wherever it is shown, and none is shown
    // that cannot be known.
    public static class V316WatchOneNumberTests
    {
        public static void Run()
        {
            Unknown();
            KnownFromHistory();
            SamePercent();
            Wall();
            Counts();
            Rate();
            Newest();
            Wiring();
        }

        const string Start = "Start executing an instruction. Instruction name: {0}. Instruction pointer: {1}";

        static Session ApplyOs()
        {
            Session s = V316WatchOutcomeTests.Smsts(0, "Set a global environment variable _SMSTSPackageName=Windows 11",
                0, string.Format(Start, "Partition Disk", 1), 1, "Successfully completed the action (Partition Disk) with the exit win32 code 0",
                1, string.Format(Start, "Apply Operating System", 2));
            return s;
        }

        static readonly DateTime T0 = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);

        static void Unknown()
        {
            Session s = ApplyOs();
            DateTime now = T0.AddMinutes(18);
            T.Check(!DevicePercent.Known(s, null), "no plan: the total is not known");
            T.Check(!DevicePercent.Of(s, now, null).HasValue, "no plan: no percent");
            T.Check(DeploymentEstimate.Make(s, now, TimeSpan.Zero, null) == null, "no plan: no time left");
            OverviewDevice o = new OverviewDevice();
            o.Customer = "Contoso"; o.Kind = OverviewKinds.Agents; o.S = s;
            o.D = new RemoteDeployment();
            o.D.Device = "CONTOSO-PC204"; o.D.State = State.Installing; o.D.LastUtc = now;
            NowRow r = OverviewModel.NowOf(o, null, now);
            T.Eq("Step 2, 18 min so far, total not known", OverviewRange.LeftText(r), "no plan: Overview says the step and the time");
            FoundDevice f = FoundDevice.Of(o);
            T.Eq("Deploying, step 2", DeviceRows.StateLabel(f, now), "no plan: Devices says the step");
            foreach (WatchSummary.StripCell c in WatchSummary.Strip(s, now)) T.Check(c.Count == "1 done" && c.Percent == 0, "no plan: the strip counts to no total: " + c.Count + ", " + c.Percent);
            HeroText h = HeroText.NoTotal(DevicePercent.StepText(s, now));
            string fold = WatchSummary.FoldLine(s, State.Installing, 0.9, h, "18 min");
            T.Check(fold.StartsWith("Step 2", StringComparison.Ordinal) && !fold.Contains("%"), "no plan: the folded head: " + fold);
        }

        static void KnownFromHistory()
        {
            Session s = ApplyOs();
            ExpectedTimes e = new ExpectedTimes();
            HistoryStats h = new HistoryStats();
            h.Count = 4; h.Total = 3600; h.Profile = "Windows 11";
            e.History = h;
            int? p = DevicePercent.Of(s, T0.AddMinutes(18), e);
            T.Check(p.HasValue && p.Value < 40, "history: earlier runs of the same task sequence give the total: " + p);
            h.Profile = null;
            T.Check(!DevicePercent.Known(s, e), "history: runs of other task sequences do not");
        }

        static OverviewSnapshot Snap(out DateTime now)
        {
            now = DateTime.UtcNow;
            return new OverviewLoader(OverviewDemo.Sources(now)).Read(now, true);
        }

        static void SamePercent()
        {
            DateTime now;
            OverviewSnapshot snap = Snap(out now);
            OverviewData all = OverviewModel.Build(snap, new OverviewFilter(), now, now.Date, null);
            OverviewFilter only = new OverviewFilter();
            only.Customer = "Contoso";
            OverviewData one = OverviewModel.Build(snap, only, now, now.Date, null);
            List<FoundDevice> rows = DeviceRows.Build(snap, null, null, TimeRange.Week, now);
            int compared = 0;
            foreach (NowRow r in all.Now)
            {
                if (r.Dev.S == null || !r.Percent.HasValue) continue;
                string pct = ((int)r.Percent.Value) + " %";
                foreach (NowRow q in one.Now) if (q.Dev == r.Dev) { T.Eq(r.Percent, q.Percent, "one percent: the filter of Overview does not change it, " + r.Dev.D.Device); compared++; }
                foreach (FoundDevice f in rows) if (f.Loaded == r.Dev) { T.Check(DeviceRows.StateLabel(f, now.AddSeconds(40)).StartsWith("Deploying " + pct, StringComparison.Ordinal), "one percent: Devices says " + pct + ": " + DeviceRows.StateLabel(f, now)); compared++; }
                // Watch: the same expected times and the clock of the upload.
                int? w = DevicePercent.Of(r.Dev.S, DevicePercent.Clock(r.Dev.S, r.Dev.Kind == OverviewKinds.Agents, now), DevicePercent.For(snap, r.Dev.Customer, r.Dev.S, null, now));
                T.Eq((double)w.Value, r.Percent.Value, "one percent: Watch, " + r.Dev.D.Device);
            }
            T.Check(compared >= 4, "one percent: devices were compared, " + compared);
        }

        static void Wall()
        {
            DateTime now;
            OverviewSnapshot snap = Snap(out now);
            OverviewModel.Build(snap, new OverviewFilter(), now, now.Date, null);
            OverviewDevice o = snap.Devices.Find(delegate (OverviewDevice x) { return x.Kind == OverviewKinds.Agents && x.S != null && x.D.Key != null && x.Running(now) && DevicePercent.Of(x, now).HasValue; });
            T.Check(o != null, "wall: a device that deploys");
            if (o == null) return;
            WallTile t = new WallTile();
            t.Key = o.D.Key; t.Device = o.D.Device; t.LastUtc = o.D.LastUtc; t.Items = 28; t.Done = 4;
            t.State = WallState.Running;
            T.Eq(DevicePercent.Of(o, now), DevicePercent.OfTile(t, now), "wall: the percent of the other pages");
            t.LastUtc = o.D.LastUtc.AddMinutes(10);
            T.Check(!DevicePercent.OfTile(t, now).HasValue, "wall: no percent when Overview's session is older than the upload");
            t.Known = null;
            T.Eq(4.0 / 28, t.Bar, "wall: then the bar is the count beside it");
        }

        static void Counts()
        {
            DateTime now;
            OverviewSnapshot snap = Snap(out now);
            foreach (OverviewDevice o in snap.Devices)
            {
                if (o.S == null || TsWatch.Of(o.S, now).Is) continue;
                ItemCounts c = ItemCounts.Of(o.S);
                string line = WatchHead.Line(o.S, WatchHead.Overall(o.S, false));
                T.Check(line.Contains(c.Done + " of " + c.Total + " items done"), "one count: the head, " + o.D.Device + ": " + line);
                T.Eq("Items " + c.Total, WatchSummary.ListTab(o.S, now), "one count: the tab");
                T.Check(WatchSummary.StatusCounts(o.S, now, false).Contains(c.Total + " items, " + c.Done + " done"), "one count: the status bar");
                State st; string text;
                RecentStore.StateOf(o.S, out st, out text);
                T.Check(text.StartsWith(c.Done + " of " + c.Total + " done", StringComparison.Ordinal), "one count: the lists");
                T.Eq(c.Total.ToString(), AgentData.Summary(o.S, now, false)["items"], "one count: the upload, so the wall and the lists of agents");
                return;
            }
            T.Check(false, "one count: the demo has an Autopilot device");
        }

        static void Rate()
        {
            DateTime now;
            OverviewSnapshot snap = Snap(out now);
            OverviewFilter f = new OverviewFilter();
            OverviewData d = OverviewModel.Build(snap, f, now, now.Date, null);
            RangeReport rep = RangeReport.Build(snap, null, f, TimeRange.Week, now, false);
            T.Eq(rep.Now.Rate, d.Week.SuccessRate.Value, "one rate: the classic and the new layout");
            T.Eq(rep.Now.RunsText, d.Week.Runs.RunsText, "one rate: of the same runs");
            int more, bad = 0, ok = 0;
            foreach (CustomerBar b in OverviewRange.ByCustomer(rep, 50, out more)) { bad += b.Failed; ok += b.Done; }
            T.Check(ok == rep.Now.Success && ok + bad == rep.Now.Ended, "one rate: By customer splits the same runs");
        }

        static void Newest()
        {
            List<OverviewDevice> l = new List<OverviewDevice>();
            for (int k = 0; k < OverviewLoader.MaxSessions + 5; k++)
            {
                OverviewDevice o = new OverviewDevice();
                o.Customer = "Fabrikam"; o.Kind = OverviewKinds.Agents; o.D = new RemoteDeployment();
                if (k < OverviewLoader.MaxSessions) o.S = new Session();
                l.Add(o);
            }
            T.Check((OverviewModel.NewestOnlyText(l) ?? "").Contains("newest 150 devices of Fabrikam"), "newest: said when a customer has more than are read");
            l.RemoveRange(OverviewLoader.MaxSessions, 5);
            T.Check(OverviewModel.NewestOnlyText(l) == null, "newest: not otherwise");
        }

        static void Wiring()
        {
            string parts = File.ReadAllText("src/Ui.V3WatchParts.cs"), main = File.ReadAllText("src/Ui.MainForm.cs");
            T.Check(!parts.Contains("Squeeze") && parts.Contains("Box(g, y, inner, \"WHAT TO DO\", info.Todo") && parts.Contains("OnMouseWheel"), "details: What to do is always drawn, and a short card scrolls");
            T.Check(parts.IndexOf("y = PaintBoxes(g, body.Top - scroll, inner);", StringComparison.Ordinal) > 0, "details: in a short card it comes before the facts");
            T.Check(main.Contains("cFindings.Count = s.Findings.Count;"), "findings: the tile counts what the tab counts");
            T.Check(main.Contains("FitTimeline"), "timeline: a narrow window keeps the text of the event");
            T.Check(File.ReadAllText("src/Ui.Support.cs").Contains("expected = DevicePercent.For(snap, whose, s, r"), "one percent: Watch and Compact take the shared times");
        }
    }
}
