namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;

    // The new Overview and Watch (package P2): the numbers that follow the range, the head line, the bars by customer, the
    // words of the Watch head and cards, and source checks of the two pages.
    public static class V30OverviewTests
    {
        static readonly DateTime Now = new DateTime(2026, 12, 14, 10, 30, 0, DateTimeKind.Utc);
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static void Run()
        {
            Kpis();
            Deltas();
            Head();
            Bars();
            Cards();
            Status();
            Facts();
            Card();
            PhaseCards();
            ItemRows();
            Explains();
            Signatures();
            Sources();
        }

        // ---------- made-up data ----------

        static BatchRow Row(string customer, string device, string result, double minutes)
        {
            BatchRow r = new BatchRow();
            r.Device = device;
            r.Result = result;
            r.Seconds = minutes * 60;
            r.StartUtc = Now.AddHours(-2);
            r.EndUtc = r.Result == ReportResult.Running ? (DateTime?)null : Now.AddHours(-1);
            OverviewDevice o = new OverviewDevice();
            o.Customer = customer;
            o.D = new RemoteDeployment();
            o.D.Device = device;
            r.Dev = o;
            return r;
        }

        static RangeReport Report(TimeRange r, List<BatchRow> rows, List<BatchRow> before)
        {
            RangeReport rep = new RangeReport();
            rep.Range = r;
            rep.FromUtc = r.FromUtc(Now);
            rep.ToUtc = Now;
            rep.Rows = rows;
            rep.Now = CustomerReportBatch.Count(rows);
            if (before != null) rep.Before = CustomerReportBatch.Count(before);
            return rep;
        }

        static List<BatchRow> Many(string customer, string prefix, int done, int failed, double minutes)
        {
            List<BatchRow> l = new List<BatchRow>();
            for (int i = 0; i < done; i++) l.Add(Row(customer, prefix + "D" + i, ReportResult.Done, minutes));
            for (int i = 0; i < failed; i++) l.Add(Row(customer, prefix + "F" + i, ReportResult.Failed, minutes));
            return l;
        }

        static OverviewData Data(int deploying, int failed, int slow)
        {
            OverviewData d = new OverviewData();
            d.HasAgents = true;
            for (int i = 0; i < deploying; i++)
            {
                NowRow n = new NowRow();
                n.Dev = new OverviewDevice();
                n.Dev.Customer = "Contoso";
                n.Dev.D = new RemoteDeployment();
                n.Dev.D.Device = "CONTOSO-LT" + i;
                n.Dev.D.EnrollUser = "Jonas Lund";
                n.Percent = 40 + i;
                n.Phase = "Apps";
                n.WaitsFor = "Contoso VPN Client";
                n.Left = "~5 min left";
                n.Failed = i < failed;
                n.Slow = !n.Failed && i < failed + slow;
                d.Now.Add(n);
            }
            return d;
        }

        // ---------- the four cards ----------

        static void Kpis()
        {
            List<BatchRow> rows = Many("Contoso", "c", 14, 3, 40);
            rows.AddRange(Many("Fabrikam", "f", 7, 1, 40));
            RangeReport rep = Report(TimeRange.Week, rows, Many("Contoso", "x", 24, 4, 46));
            List<RangeKpi> k = OverviewRange.Kpis(Data(6, 1, 2), rep, TimeRange.Week);
            T.Eq(4, k.Count, "four cards");
            T.Eq("Deploying now", k[0].Label, "first card");
            T.Eq("6", k[0].Value, "deploying now");
            T.Eq("1 failed", k[0].Delta, "deploying now says the failed ones");
            T.Eq(3, k[0].Level, "failed is bad");
            T.Eq("Finished", k[1].Label, "second card");
            T.Eq("25", k[1].Value, "finished is done, done with failures and failed");
            T.Eq("on 25 devices", k[1].Delta, "finished on n devices");
            T.Eq("Success rate", k[2].Label, "third card");
            T.Eq("84 %", k[2].Value, "success rate is done of what ended");
            T.Eq("Median time", k[3].Label, "fourth card");
            T.Eq("40 min", k[3].Value, "median time");
            T.Check(k[0].Link && k[1].Link && k[2].Link, "cards with something behind them link");

            List<RangeKpi> slow = OverviewRange.Kpis(Data(3, 0, 1), rep, TimeRange.Week);
            T.Eq("1 slower than usual", slow[0].Delta, "slower than usual");
            T.Eq(2, slow[0].Level, "slower is a warning");
            List<RangeKpi> fine = OverviewRange.Kpis(Data(2, 0, 0), rep, TimeRange.Week);
            T.Eq("All on track", fine[0].Delta, "all on track");
            T.Eq(1, fine[0].Level, "on track is good");
            List<RangeKpi> none = OverviewRange.Kpis(Data(0, 0, 0), rep, TimeRange.Week);
            T.Eq("Nothing running", none[0].Delta, "nothing running");
            T.Check(!none[0].Link, "nothing to open");
            T.Eq(0, OverviewRange.Kpis(new OverviewData(), rep, TimeRange.Week).Count, "no source, no cards");
            T.Eq(0, OverviewRange.Kpis(null, rep, TimeRange.Week).Count, "no data, no cards");

            // The same devices twice count once.
            List<BatchRow> twice = new List<BatchRow>();
            twice.Add(Row("Contoso", "A1", ReportResult.Failed, 30));
            twice.Add(Row("Contoso", "a1", ReportResult.Done, 30));
            twice.Add(Row("Fabrikam", "A1", ReportResult.Done, 30));
            twice.Add(Row("Contoso", "B1", ReportResult.Running, 0));
            T.Eq(2, OverviewRange.FinishedDevices(Report(TimeRange.Day, twice, null)), "one device deployed twice counts once, a running one not at all");
            List<RangeKpi> one = OverviewRange.Kpis(Data(0, 0, 0), Report(TimeRange.Day, twice.GetRange(0, 1), null), TimeRange.Day);
            T.Eq("on 1 device", one[1].Delta, "one device");

            // Nothing finished in the range.
            RangeReport empty = Report(TimeRange.Month, new List<BatchRow>(), null);
            List<RangeKpi> e = OverviewRange.Kpis(Data(1, 0, 0), empty, TimeRange.Month);
            T.Eq("0", e[1].Value, "no finished");
            T.Eq("Nothing finished", e[1].Delta, "no finished text");
            T.Eq("-", e[2].Value, "no rate");
            T.Eq("-", e[3].Value, "no median");
            T.Check(e[2].Ring == null, "no ring without a rate");
        }

        static void Deltas()
        {
            CustomerReportBatch.Numbers a = new CustomerReportBatch.Numbers(), b = new CustomerReportBatch.Numbers();
            int lv;
            // No earlier span: no delta text.
            T.Eq("", OverviewRange.RateDelta(a, null, TimeRange.Week, out lv), "no Before, no rate delta");
            T.Eq("", OverviewRange.TimeDelta(a, null, TimeRange.Week, out lv), "no Before, no time delta");
            // The earlier span has no finished device (Rate -1): none either.
            a.Rate = 76; b.Rate = -1; a.Median = 2520; b.Median = 0;
            T.Eq("", OverviewRange.RateDelta(a, b, TimeRange.Week, out lv), "Before without data, no rate delta");
            T.Eq("", OverviewRange.TimeDelta(a, b, TimeRange.Week, out lv), "Before without data, no time delta");
            b.Rate = 82; b.Median = 2760;
            T.Eq("\u22126 pts against the 7 days before", OverviewRange.RateDelta(a, b, TimeRange.Week, out lv), "rate down");
            T.Eq(2, lv, "six points down is a warning");
            T.Eq("4 min faster", OverviewRange.TimeDelta(a, b, TimeRange.Week, out lv), "faster");
            T.Eq(1, lv, "faster is good");
            b.Rate = 91;
            OverviewRange.RateDelta(a, b, TimeRange.Week, out lv);
            T.Eq(3, lv, "fifteen points down is bad");
            b.Rate = 70;
            T.Eq("+6 pts against the 7 days before", OverviewRange.RateDelta(a, b, TimeRange.Week, out lv), "rate up");
            T.Eq(1, lv, "up is good");
            b.Rate = 76;
            T.Eq("Same as the 7 days before", OverviewRange.RateDelta(a, b, TimeRange.Week, out lv), "no change");
            T.Eq(0, lv, "no change is quiet");
            b.Median = 2000;
            T.Eq("8 min slower", OverviewRange.TimeDelta(a, b, TimeRange.Week, out lv), "slower");
            T.Eq(2, lv, "much slower is a warning");
            b.Median = 2500;
            T.Eq("Same as the 7 days before", OverviewRange.TimeDelta(a, b, TimeRange.Week, out lv), "half a minute is the same");
            b.Median = 2400;
            OverviewRange.TimeDelta(a, b, TimeRange.Week, out lv);
            T.Eq(0, lv, "a little slower is quiet");
            // The words of the earlier span.
            T.Eq("the period before", OverviewRange.Before(TimeRange.Today), "before Today");
            T.Eq("the 24 hours before", OverviewRange.Before(TimeRange.Day), "before 24 h");
            T.Eq("the 3 days before", OverviewRange.Before(TimeRange.ThreeDays), "before 3 d");
            T.Eq("the 30 days before", OverviewRange.Before(TimeRange.Month), "before 30 d");
            T.Eq("the 90 days before", OverviewRange.Before(TimeRange.Quarter), "before 90 d");
            T.Eq("the 12 months before", OverviewRange.Before(TimeRange.Year), "before 12 mo");
            // The cards use the delta only when Before has data.
            List<BatchRow> rows = Many("Contoso", "c", 19, 6, 42);
            RangeReport withBefore = Report(TimeRange.Week, rows, Many("Contoso", "x", 41, 9, 46));
            RangeReport without = Report(TimeRange.Week, rows, null);
            List<RangeKpi> k1 = OverviewRange.Kpis(Data(0, 0, 0), withBefore, TimeRange.Week);
            List<RangeKpi> k2 = OverviewRange.Kpis(Data(0, 0, 0), without, TimeRange.Week);
            T.Eq("19 of 25 runs \u00b7 \u22126 pts against the 7 days before", k1[2].Delta, "card says of how many runs, and has the rate delta");
            T.Eq("4 min faster", k1[3].Delta, "card has the time delta");
            T.Eq("19 of 25 runs", k2[2].Delta, "card has only the runs without Before");
            T.Eq("", k2[3].Delta, "card has none without Before (time)");
            // Done with failures is finished, but not a success.
            List<BatchRow> mixed = new List<BatchRow>();
            mixed.Add(Row("Contoso", "A", ReportResult.Done, 30));
            mixed.Add(Row("Contoso", "B", ReportResult.DoneWithFailures, 30));
            List<RangeKpi> k3 = OverviewRange.Kpis(Data(0, 0, 0), Report(TimeRange.Week, mixed, null), TimeRange.Week);
            T.Eq("2", k3[1].Value, "done with failures is finished");
            T.Eq("50 %", k3[2].Value, "done with failures is not a success");
        }

        static void Head()
        {
            DateTime mon = new DateTime(2026, 12, 14, 9, 0, 0);
            T.Eq("Monday 14 December \u00b7 Intune and SCCM \u00b7 every card follows Last 7 days", OverviewRange.Head(mon, null, DeviceSides.Both, TimeRange.Week, Inv), "head, all customers");
            T.Eq("Monday 14 December \u00b7 Contoso \u00b7 Intune and SCCM \u00b7 every card follows Last 30 days", OverviewRange.Head(mon, "Contoso", DeviceSides.Both, TimeRange.Month, Inv), "head with a customer");
            T.Eq("Monday 14 December \u00b7 Intune \u00b7 every card follows Today", OverviewRange.Head(mon, "", DeviceSides.Intune, TimeRange.Today, Inv), "head, Intune and Today");
            T.Eq("Monday 14 December \u00b7 SCCM \u00b7 every card follows Last 24 hours", OverviewRange.Head(mon, null, DeviceSides.Sccm, TimeRange.Day, Inv), "head, SCCM");
            T.Check(OverviewRange.Head(mon, null, null, null, null).EndsWith("Last 7 days", StringComparison.Ordinal), "head with nothing set is the default range");
            string a, b;
            int lv;
            OverviewRange.Title(true, 6, 3, 2, out a, out b, out lv);
            T.Eq("6 deploying", a, "title first part");
            T.Eq("3 need attention", b, "title second part");
            T.Eq(2, lv, "title level error");
            OverviewRange.Title(true, 0, 1, 1, out a, out b, out lv);
            T.Eq("Nothing deploying", a, "nothing deploying");
            T.Eq("1 needs attention", b, "one needs attention");
            T.Eq(1, lv, "title level warning");
            OverviewRange.Title(true, 2, 0, 0, out a, out b, out lv);
            T.Eq("nothing needs you", b, "nothing needs you");
            T.Eq(0, lv, "calm");
            OverviewRange.Title(false, 0, 0, 0, out a, out b, out lv);
            T.Eq("Overview", a, "no source");
        }

        static void Bars()
        {
            List<BatchRow> rows = new List<BatchRow>();
            rows.AddRange(Many("Contoso", "c", 12, 3, 40));
            rows.AddRange(Many("Fabrikam", "f", 7, 1, 40));
            rows.AddRange(Many("Northwind", "n", 4, 0, 40));
            rows.AddRange(Many("Adatum", "a", 2, 1, 40));
            rows.Add(Row("Woodgrove", "w1", ReportResult.Running, 0));
            RangeReport rep = Report(TimeRange.Week, rows, null);
            int more;
            List<CustomerBar> bars = OverviewRange.ByCustomer(rep, 10, out more);
            T.Eq(5, bars.Count, "a bar per customer");
            T.Eq(0, more, "all fit");
            T.Eq("Contoso", bars[0].Name, "busiest first");
            T.Eq("12 done \u00b7 3 failed", bars[0].Text, "text of the first");
            T.Eq(80, bars[0].OkPercent, "ok share");
            T.Eq(20, bars[0].BadPercent, "bad share");
            T.Eq("Fabrikam", bars[1].Name, "second");
            T.Eq(88, bars[1].OkPercent, "7 of 8 rounds to 88");
            T.Eq("4 done", bars[2].Text, "no failed, no text for it");
            T.Eq(100, bars[2].OkPercent, "all ok");
            T.Eq(0, bars[2].BadPercent, "none bad");
            T.Eq("Adatum", bars[3].Name, "fewer finished comes later");
            T.Eq(67, bars[3].OkPercent, "2 of 3");
            T.Eq(33, bars[3].BadPercent, "1 of 3");
            T.Eq("Woodgrove", bars[4].Name, "only running comes last");
            T.Eq("1 still running", bars[4].Text, "running text");
            T.Eq(0, bars[4].OkPercent + bars[4].BadPercent, "no bar when nothing finished");
            foreach (CustomerBar b in bars)
                if (b.Done + b.Failed > 0) T.Eq(100, b.OkPercent + b.BadPercent, "shares of " + b.Name + " add up to 100");
            List<CustomerBar> few = OverviewRange.ByCustomer(rep, 3, out more);
            T.Eq(3, few.Count, "only the first three");
            T.Eq(2, more, "two more");
            T.Eq(0, OverviewRange.ByCustomer(null, 3, out more).Count, "no report, no bars");
            // A device with no customer name.
            List<BatchRow> one = new List<BatchRow>();
            one.Add(Row("", "x1", ReportResult.Done, 10));
            T.Eq(OverviewRange.Unnamed, OverviewRange.ByCustomer(Report(TimeRange.Day, one, null), 3, out more)[0].Name, "no name");
        }

        static void Cards()
        {
            OverviewData d = Data(8, 1, 0);
            List<NowCardData> c = OverviewRange.Cards(d, 6);
            T.Eq(6, c.Count, "up to six cards");
            T.Eq("CONTOSO-LT0", c[0].Name, "first name");
            T.Eq("Contoso \u00b7 Jonas Lund", c[0].Who, "who");
            T.Eq("Apps \u00b7 Contoso VPN Client", c[0].Step, "step");
            T.Check(c[0].Failed && c[0].Left == "Failed at 40 %", "failed card says where");
            T.Eq("40%", c[0].PercentText, "percent text");
            T.Eq("~5 min left", c[1].Left, "time left");
            T.Eq(0, OverviewRange.Cards(null, 6).Count, "no data");
        }

        // ---------- Watch ----------

        static void Status()
        {
            DateTime last = Now.AddSeconds(-4);
            T.Eq("Watching \u00b7 updated 4 s ago", WatchHead.Status(Modes.Agent, true, last, Now), "watching, 4 s");
            T.Eq("Watching \u00b7 updated 2 min ago", WatchHead.Status(Modes.Intune, true, Now.AddMinutes(-2), Now), "watching, 2 min");
            T.Eq("Watching this PC \u00b7 updated just now", WatchHead.Status(Modes.Live, true, Now.AddSeconds(-1), Now), "this PC");
            T.Eq("Watching \u00b7 reading\u2026", WatchHead.Status(Modes.Agent, true, null, Now), "watching, not read yet");
            T.Eq("Paused \u00b7 updated 2 min ago", WatchHead.Status(Modes.Agent, false, Now.AddMinutes(-2), Now), "paused");
            T.Eq("Not watching", WatchHead.Status(Modes.Sccm, false, null, Now), "not watching");
            T.Eq("Not watching", WatchHead.Status(Modes.Sccm, false, DateTime.MinValue, Now), "not watching, never read");
            T.Eq("Saved session", WatchHead.Status(Modes.File, false, Now, Now), "file session");
            T.Eq("Saved session", WatchHead.Status(Modes.File, true, Now, Now), "file session never watches");
            T.Eq("Log folder", WatchHead.Status(Modes.Folder, false, Now, Now), "folder");
            T.Eq("Demo data", WatchHead.Status(Modes.Demo, false, Now, Now), "demo");
            T.Eq(1, WatchHead.StatusLevel(Modes.Agent, true), "watching is good");
            T.Eq(0, WatchHead.StatusLevel(Modes.Agent, false), "paused is quiet");
            T.Eq(0, WatchHead.StatusLevel(Modes.File, true), "file is quiet");
            T.Eq("Pause", WatchHead.ButtonText(Modes.Agent, true), "button while watching");
            T.Eq("Watch", WatchHead.ButtonText(Modes.Agent, false), "button while paused");
            T.Check(WatchHead.CanWatch(Modes.Live) && WatchHead.CanWatch(Modes.Intune) && !WatchHead.CanWatch(Modes.File) && !WatchHead.CanWatch(Modes.Folder), "what can be watched");
            T.Eq("Contoso / CONTOSO-LT0433", WatchHead.Crumb("Contoso", Modes.Agent, "CONTOSO-LT0433"), "crumb with customer");
            T.Eq("Intune / PC1", WatchHead.Crumb(null, "Intune", "PC1"), "crumb with the source");
            T.Eq("This PC / PC1", WatchHead.Crumb("", null, "PC1"), "crumb of this PC");
        }

        static void Facts()
        {
            string[] f = WatchHead.Facts("Agent 2.9.2", true, "Autopilot", "Contoso laptops", null, "Windows 11 24H2", null);
            T.Eq(3, f.Length, "three facts");
            T.Eq("Agent 2.9.2", f[0], "source first");
            T.Eq("Autopilot \u00b7 Contoso laptops", f[1], "kind and profile in one chip");
            T.Eq("Windows 11 24H2", f[2], "OS");
            T.Eq(1, WatchHead.Facts("Intune", false, null, null, null, "Windows 11", null).Length - 0, "no mode without a customer");
        }

        static Session Failed()
        {
            Session s = new Session();
            s.Computer = "CONTOSO-LT0433";
            Tracker t = new Tracker(s);
            List<Obs> l = new List<Obs>();
            l.Add(Ob("p1", -50, State.Succeeded, "Contoso \u2013 Set time zone", Kinds.Script, Phases.Scripts, null));
            l.Add(Ob("p2", -45, State.Failed, "Windows Autopatch \u2013 Client Setup", Kinds.Script, Phases.Scripts, 8));
            l.Add(Ob("p3", -40, State.Succeeded, "Contoso \u2013 Remove consumer apps", Kinds.Script, Phases.Scripts, null));
            l.Add(Ob("a1", -30, State.Succeeded, "Contoso VPN Client", Kinds.Win32App, Phases.IntuneApps, null));
            l.Add(Ob("a2", -20, State.Pending, "Contoso Expenses 3.1", Kinds.Win32App, Phases.IntuneApps, null));
            t.ApplyAll(l);
            Finding f = new Finding();
            f.Kind = FindingKinds.Failed;
            f.Severity = 2;
            f.ItemKey = "p2";
            f.Title = "Windows Autopatch failed";
            f.Message = "The script ended with exit code 8: the Autopatch client was not installed yet.";
            f.Hint = "Intune retries the script up to 3 times.";
            f.TimeUtc = Now.AddMinutes(-45);
            s.Findings.Add(f);
            return s;
        }

        static Obs Ob(string key, double minAgo, State st, string name, string kind, string phase, long? exit)
        {
            Obs o = new Obs();
            o.TimeUtc = Now.AddMinutes(minAgo);
            o.Source = "test";
            o.ItemKey = key;
            o.ItemName = name;
            o.ItemKind = kind;
            o.PhaseKey = phase;
            o.State = st;
            o.ExitCode = exit;
            o.Text = "at " + minAgo;
            return o;
        }

        static void Card()
        {
            Session s = Failed();
            State o = WatchHead.Overall(s, false);
            T.Eq(State.Failed, o, "overall failed");
            T.Eq(State.Unknown, WatchHead.Overall(s, true), "no news is unknown");
            T.Eq("Windows Autopatch \u2013 Client Setup failed", WatchHead.Title(s, o), "title names the failed item");
            T.Eq("FAILED \u00b7 38 MIN", WatchHead.Kicker(o, "38 min"), "kicker");
            T.Eq("DONE", WatchHead.Kicker(State.Succeeded, ""), "kicker without time");
            string line = WatchHead.Line(s, o);
            T.Check(line.StartsWith("Script, exit code 8", StringComparison.Ordinal), "line starts with the kind and the exit code: " + line);
            T.Check(line.Contains("3 of 5 items done; 1 was still waiting when it stopped."), "line counts the items: " + line);
            T.Eq(WatchHead.Bad, WatchHead.OverallLevel(o, false), "failed is bad");
            T.Eq(WatchHead.Quiet, WatchHead.OverallLevel(o, true), "no number is quiet");
            T.Eq("Nothing has been seen on this device yet.", WatchHead.Line(new Session(), State.Unknown), "empty session");
            T.Eq("No news yet", WatchHead.Title(new Session(), State.Unknown), "empty title");
            T.Eq("Deployment finished", WatchHead.Title(s, State.Succeeded), "done title");
        }

        static void PhaseCards()
        {
            Session s = Failed();
            List<WatchHead.PhaseCard> p = WatchHead.Phases(s, Now);
            T.Eq(2, p.Count, "two phases");
            WatchHead.PhaseCard scripts = null, apps = null;
            foreach (WatchHead.PhaseCard c in p) { if (c.Key == Phases.Scripts) scripts = c; else if (c.Key == Phases.IntuneApps) apps = c; }
            T.Check(scripts != null && apps != null, "both phases found");
            T.Eq("2 of 3 \u00b7 1 failed", scripts.Sub, "scripts sub");
            T.Eq(WatchHead.Bad, scripts.Level, "scripts are bad");
            T.Eq("1 of 2", apps.Sub, "apps sub has no time while waiting");
            T.Eq(WatchHead.Quiet, apps.Level, "apps are quiet");
            T.Check(apps.Percent >= 0 && apps.Percent <= 100 && scripts.Percent == 100, "percent is between 0 and 100");
            T.Eq("2 of 3 done \u00b7 1 failed", PhaseLineOf(s, Phases.Scripts), "phase line");
        }

        static string PhaseLineOf(Session s, string key)
        {
            foreach (Phase p in s.OrderedPhases) if (p.Key == key) return WatchHead.PhaseLine(p);
            return "";
        }

        static void ItemRows()
        {
            Session s = Failed();
            WatchHead.ItemRow ok = WatchHead.Row(s.Find("p1"), Now);
            T.Eq("PS", ok.Icon, "script icon");
            T.Eq("Done", ok.Chip, "done chip");
            T.Eq(WatchHead.Good, ok.Level, "done is good");
            T.Eq("Script \u00b7 finished: success", ok.Sub, "sub of a done script");
            WatchHead.ItemRow bad = WatchHead.Row(s.Find("p2"), Now);
            T.Eq("Failed \u00b7 8", bad.Chip, "failed chip has the exit code");
            T.Check(bad.Failed && bad.Level == WatchHead.Bad, "failed row");
            WatchHead.ItemRow wait = WatchHead.Row(s.Find("a2"), Now);
            T.Eq("Waiting", wait.Chip, "waiting chip");
            T.Eq("\u2013", wait.Time, "no time while waiting");
            T.Eq("APP", wait.Icon, "app icon");
            T.Eq("Win32 app", wait.Sub, "waiting sub");
            T.Eq("PS", WatchHead.Icon(Kinds.Script), "icon table");
            T.Eq("?", WatchHead.Icon(null), "icon of nothing");
            T.Eq("WIN", WatchHead.Icon("Windows thing"), "icon of an unknown kind is three letters");
            Item inst = new Item();
            inst.StateName = "Installing";
            inst.Percent = 42;
            T.Eq("Installing 42 %", WatchHead.Chip(inst), "installing chip with percent");
            T.Eq(WatchHead.Running, WatchHead.ChipLevel(State.Installing), "installing is running");
            T.Eq(WatchHead.Warn, WatchHead.ChipLevel(State.WaitingReboot), "restart is a warning");
        }

        static void Explains()
        {
            Session s = Failed();
            WatchHead.Explain e = WatchHead.Of(s, s.Find("p2"), Now);
            T.Eq("Script", e.Where, "where");
            T.Eq("Windows Autopatch \u2013 Client Setup", e.Title, "title");
            T.Check(e.What.StartsWith("The script ended with exit code 8", StringComparison.Ordinal), "what happened is the finding's message");
            T.Eq("Intune retries the script up to 3 times.", e.Todo, "what to do is the finding's hint");
            T.Check(e.Bad, "bad");
            WatchHead.Explain plain = WatchHead.Of(s, s.Find("p1"), Now);
            T.Check(plain.What.StartsWith("It finished", StringComparison.Ordinal), "a done item says it finished: " + plain.What);
            T.Check(string.IsNullOrEmpty(plain.Todo) && !plain.Bad, "a done item has nothing to do");
            // Without a finding a failed item gets its code.
            s.Findings.Clear();
            WatchHead.Explain noFinding = WatchHead.Of(s, s.Find("p2"), Now);
            T.Check(noFinding.What.StartsWith("It failed with exit code 8", StringComparison.Ordinal), "failed item without a finding: " + noFinding.What);
            WatchHead.Explain waiting = WatchHead.Of(s, s.Find("a2"), Now);
            T.Check(waiting.What == "Waiting.", "waiting item: " + waiting.What);
            string guid = Guid.NewGuid().ToString();
            Item g = new Item();
            g.Key = guid;
            g.Name = "x";
            g.Kind = Kinds.Script;
            T.Eq("Script \u00b7 " + guid, WatchHead.Of(new Session(), g, Now).Where, "a guid key is shown");
        }

        // ---------- source checks ----------

        static void Signatures()
        {
            Session s = Failed();
            V3WatchState w = new V3WatchState();
            w.S = s;
            w.Mode = Modes.Agent;
            w.Overall = WatchHead.Overall(s, false);
            w.Progress = 0.5;
            w.Elapsed = "10 min";
            string a = WatchHead.Signature(w);
            T.Eq(a, WatchHead.Signature(w), "the same state has the same signature");
            T.Eq("none", WatchHead.Signature(null), "no state");
            w.Progress = 0.6;
            T.Check(a != WatchHead.Signature(w), "progress changes the signature");
            w.Progress = 0.5;
            Tracker t = new Tracker(s);
            List<Obs> l = new List<Obs>();
            l.Add(Ob("a2", -1, State.Installing, "Contoso Expenses 3.1", Kinds.Win32App, Phases.IntuneApps, null));
            t.ApplyAll(l);
            T.Check(a != WatchHead.Signature(w), "an item that changed state changes the signature");
            w.Watching = true;
            string b = WatchHead.Signature(w);
            w.Watching = false;
            T.Check(b != WatchHead.Signature(w), "watching changes the signature");
            // The line of an overall that still runs says what failed.
            T.Check(WatchHead.Line(s, State.Installing).Contains("1 failed"), "a running deployment with a failed item says so: " + WatchHead.Line(s, State.Installing));
        }

        static void WatchSources()
        {
            string page = Read("src/Ui.V3Watch.cs");
            string parts = Read("src/Ui.V3WatchParts.cs");
            string all = page + parts;
            T.Check(page.Contains("class V3WatchPage") && page.Contains("class V3WatchView"), "the new Watch page exists");
            T.Check(page.Contains("override string Id { get { return ShellPages.Watch; } }"), "Watch has its page id");
            T.Check(page.Contains("override bool UsesTimeRange { get { return false; } }") && page.Contains("override bool UsesCustomerFilter { get { return false; } }"), "Watch uses no range and no customer filter");
            T.Check(page.Contains("override Control Head { get { return head; } }"), "WatchHead is the head of the page");
            T.Check(page.Contains("override void Shot("), "Watch makes a picture");
            T.Check(!all.Contains("Stores.Open") && !all.Contains(".List(") && !all.Contains("ConnectSccm") && !all.Contains(".History("), "the Watch controls read no storage");
            T.Check(!all.Contains("CustomerUi.Book.Current =") && !all.Contains("SetLayout("), "Watch never changes the customer in use or the layout");
            T.Check(page.Contains("timer.Stop();") && page.Contains("TabEvents(false, tabHandler)"), "Deactivate stops the timer and leaves the tabs");
            T.Check(page.Contains("TabEvents(true, tabHandler)"), "Activate joins the tabs");
            T.Check(page.Contains("RestoreClassic"), "the classic views go back to the window");
            T.Check(page.Contains("void GiveBack()") && page.Contains("GiveBack();") && page.Contains("protected override void Dispose(bool disposing)"), "the classic views go back on Deactivate and Dispose");
            T.Check(page.Contains("Controls.SetChildIndex(content, 0)"), "the classic views are put back in front");
            T.Check(page.Contains("Safe.Wrap(") && page.Contains("Safe.Run("), "Watch handlers are wrapped");
            T.Check(!page.Contains("overall.Progress ="), "the page does not change the hero card");
            int lines = 0;
            foreach (string cls in new string[] { "class V3WatchHead", "class V3WatchCard", "class V3WatchTabs", "class V3ItemList", "class V3ItemDetails" }) if (parts.Contains(cls)) lines++;
            T.Eq(5, lines, "the five Watch controls exist");
            T.Check(parts.Contains("AccessibleRole.PageTabList") && parts.Contains("class V3ItemList : RowListPanel") && Read("src/Ui.RowList.cs").Contains("AccessibleRole.List"), "painted controls tell a screen reader what they are");
            T.Check(Read("src/Ui.Hero.cs").Contains("public HeroText HeroWords"), "the hero card gives its words");
            // Classic stays as it is: the classic device view code does not name the new Watch.
            T.Check(!Read("src/Ui.MainForm.cs").Contains("V3Watch"), "the classic window code does not know the new Watch");
            T.Check(!Read("src/Ui.Track.cs").Contains("V3Watch") && !Read("src/Ui.Support.cs").Contains("V3Watch"), "the classic lists and support buttons do not know the new Watch");
        }

        static string Read(string file)
        {
            string dir = AppDomain.CurrentDomain.BaseDirectory;
            for (int i = 0; i < 6; i++)
            {
                string p = Path.Combine(dir, file);
                if (File.Exists(p)) return File.ReadAllText(p);
                dir = Path.GetFullPath(Path.Combine(dir, ".."));
            }
            return "";
        }

        static void Sources()
        {
            string over = Read("src/Ui.V3Overview.cs");
            T.Check(over.Length > 0, "page source found");
            T.Check(over.Contains("class V3OverviewPage"), "the new Overview page exists");
            T.Check(!over.Contains("Stores.Open") && !over.Contains(".List(") && !over.Contains(".History(") && !over.Contains("ConnectSccm"), "V3OverviewPage reads no storage");
            T.Check(over.Contains("UsesTimeRange") && over.Contains("UsesCustomerFilter") && over.Contains("UsesSnapshot"), "the page uses the range, the customer and the snapshot");
            T.Check(over.Contains("override void Shot("), "the Overview page makes a picture of made-up data");
            T.Check(over.Contains("ctx.Report(") || over.Contains("Ctx.Report("), "the numbers come from ctx.Report");
            T.Check(over.Contains("Deactivate"), "the page stops what it started");
            string classic = Read("src/Ui.Overview.cs");
            T.Check(classic.Contains("bTryNew.Visible") && classic.Contains("public bool TryShown"), "the Try button is hidden through TryShown");
            T.Check(classic.Contains("TryNewLayout"), "the Try button raises TryNewLayout");

            WatchSources();
        }
    }
}
