namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    // An Autopilot deployment read from Intune only: honest when Intune is quiet, replaced records, the parts of the
    // deployment, the percent, the name, and a finished deployment that still shows everything.
    public static class IntuneNewsTests
    {
        public static void Run()
        {
            Quiet();
            QuietFeed();
            NewsFromChange();
            Replaced();
            ReplacedFeed();
            Parts();
            Percent();
            Names();
            Finished();
            Detail();
            MatchById();
        }

        // A VM enrolled with a chosen serial number cannot hide or replace another device's deployment: the Intune/Entra
        // device ID decides when both records have one, and the serial number only when neither has.
        static void MatchById()
        {
            DateTime now = new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);
            Func<string, string, string, int, State, RemoteDeployment> dep = delegate (string key, string serial, string id, int minutesAgo, State st)
            {
                RemoteDeployment d = new RemoteDeployment();
                d.Key = key;
                d.Device = key;
                d.Serial = serial;
                d.DeviceId = id;
                d.StartUtc = now.AddMinutes(-minutesAgo);
                d.LastUtc = now.AddMinutes(-minutesAgo + 1);
                d.State = st;
                d.StateText = st.ToString();
                return d;
            };
            string real = "c77f1175-0534-4912-90e4-a78b0b98c862", vm = "0d8f37a2-1b4e-4f1c-9a52-6b2d7e3c9f10";
            T.Check(!IntuneNews.SameDevice(dep("a", "SN1", real, 30, State.Failed), dep("b", "SN1", vm, 10, State.Installing)), "same serial, other device IDs: not the same device");
            T.Check(IntuneNews.SameDevice(dep("a", "SN1", real, 30, State.Failed), dep("b", "SN2", real, 10, State.Installing)), "same device ID: the same device, whatever the serial");
            T.Check(!IntuneNews.SameDevice(dep("a", "SN1", real, 30, State.Failed), dep("b", "SN1", null, 10, State.Installing)), "an ID on one side only: no serial fallback");
            T.Check(IntuneNews.SameDevice(dep("a", "SN1", null, 30, State.Failed), dep("b", "SN1", null, 10, State.Installing)), "no IDs on either side: the serial number decides");
            T.Check(!IntuneNews.SameDevice(dep("a", "", null, 30, State.Failed), dep("b", "", null, 10, State.Installing)), "no IDs and no serial: not the same");

            List<RemoteDeployment> l = new List<RemoteDeployment>();
            l.Add(dep("real", "SN1", real, 30, State.Failed));
            l.Add(dep("vm", "SN1", vm, 10, State.Installing));
            List<RemoteDeployment> shown = IntuneNews.Shape(l, now);
            T.Check(shown.Count == 2 && shown[0].Key == "real" && shown[0].State == State.Failed && !shown[0].Replaced, "a VM with the same serial hides nothing and replaces nothing");

            List<RemoteDeployment> run = new List<RemoteDeployment>();
            run.Add(dep("real", "SN1", real, 30, State.Installing));
            run.Add(dep("vm", "SN1", vm, 10, State.Installing));
            shown = IntuneNews.Shape(run, now);
            T.Check(shown.Count == 2 && !shown[0].Replaced, "a running deployment is not marked replaced by another device ID");

            List<RemoteDeployment> again = new List<RemoteDeployment>();
            again.Add(dep("old", "SN1", real, 30, State.Installing));
            again.Add(dep("new", "SN1", real, 10, State.Installing));
            shown = IntuneNews.Shape(again, now);
            T.Check(shown.Count == 2 && shown[0].Replaced, "the same device ID started again: the older one is replaced");

            List<RemoteDeployment> noIds = new List<RemoteDeployment>();
            noIds.Add(dep("old", "SN1", null, 30, State.Failed));
            noIds.Add(dep("new", "SN1", null, 10, State.Installing));
            shown = IntuneNews.Shape(noIds, now);
            T.Check(shown.Count == 1 && shown[0].Key == "new", "without IDs on both sides the serial number still decides, as before");
            List<RemoteDeployment> done = new List<RemoteDeployment>();
            done.Add(dep("old", "SN1", null, 30, State.Succeeded));
            done.Add(dep("new", "SN1", null, 10, State.Installing));
            shown = IntuneNews.Shape(done, now);
            T.Check(shown.Count == 1 && shown[0].Key == "new", "without IDs a finished one of the same serial is left out, as before");
        }

        // Answers the list, one deployment by ID, and its policy details, from records the test can change.
        sealed class Tenant : IGraph
        {
            public readonly List<Dictionary<string, object>> Events = new List<Dictionary<string, object>>();
            public readonly Dictionary<string, List<Dictionary<string, object>>> Details = new Dictionary<string, List<Dictionary<string, object>>>();
            public int ListReads;

            public Dictionary<string, object> Post(string url, string body) { throw new GraphException("POST is not expected here."); }
            public Dictionary<string, object> Get(string url)
            {
                string events = IntuneCatalog.EventsUrl;
                if (url == events || url.StartsWith(events + "?", StringComparison.Ordinal))
                {
                    ListReads++;
                    List<object> v = new List<object>();
                    foreach (Dictionary<string, object> x in Events) v.Add(x);
                    return new Dictionary<string, object> { { "value", v } };
                }
                string rest = url.Substring(events.Length + 1);
                int slash = rest.IndexOf('/');
                string id = Uri.UnescapeDataString(slash < 0 ? rest : rest.Substring(0, slash));
                if (slash < 0)
                {
                    foreach (Dictionary<string, object> x in Events) if ((string)x["id"] == id) return x;
                    throw new GraphException("Not found", 404);
                }
                List<object> d = new List<object>();
                List<Dictionary<string, object>> l;
                if (Details.TryGetValue(id, out l)) foreach (Dictionary<string, object> x in l) d.Add(x);
                return new Dictionary<string, object> { { "value", d } };
            }
        }

        static string Iso(DateTime t)
        {
            return t.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
        }

        // The record of the real case: started, then nothing from Intune, with account setup in progress from the start.
        static Dictionary<string, object> Record(string id, string name, string serial, DateTime start, DateTime eventTime, string state, string dev, string acc)
        {
            Dictionary<string, object> e = new Dictionary<string, object>(StringComparer.Ordinal);
            e["id"] = id;
            e["managedDeviceName"] = name;
            e["deviceSerialNumber"] = serial;
            e["deviceId"] = "00000000-0000-0000-0000-000000000000";
            e["userPrincipalName"] = "dlb@contoso.com";
            e["windowsAutopilotDeploymentProfileDisplayName"] = "Contoso Autopilot AAD";
            e["deploymentState"] = state;
            e["deviceSetupStatus"] = dev;
            e["accountSetupStatus"] = acc;
            e["deviceSetupDuration"] = "PT0S";
            e["accountSetupDuration"] = "PT0S";
            e["deploymentStartDateTime"] = Iso(start);
            e["deploymentEndDateTime"] = "0001-01-01T00:00:00Z";
            e["eventDateTime"] = Iso(eventTime);
            e["osVersion"] = "10.0.22631.2428";
            return e;
        }

        static DateTime Whole(DateTime t)
        {
            return new DateTime(t.Ticks - t.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc);
        }

        static void Quiet()
        {
            DateTime now = Whole(DateTime.UtcNow), start = now.AddHours(-5);
            List<RemoteDeployment> l = new List<RemoteDeployment>();
            l.Add(IntuneCatalog.ToDeployment(Record("e1", "ADATUM-62132", "4062-8647", start, start, "inProgress", "inProgress", "inProgress")));
            l.Add(IntuneCatalog.ToDeployment(Record("e2", "CONTOSO-LT0002", "5CG0002", now.AddMinutes(-30), now.AddMinutes(-30), "inProgress", "inProgress", "notAttempted")));
            List<RemoteDeployment> shown = IntuneNews.Shape(l, now);
            T.Eq(2, shown.Count, "Intune quiet: both deployments are listed");
            RemoteDeployment q = shown[0], busy = shown[1];
            T.Check(q.State == State.Unknown && q.StateText.StartsWith("Not known", StringComparison.Ordinal), "Intune quiet: five hours without news is not known, not installing: " + q.StateText);
            T.Check(q.StateText.Contains("no news from Intune since") && q.StateText.Contains("in progress"), "Intune quiet: the list says since when, and what Intune last said");
            T.Check(q.Stopped && q.Duration(now) == null, "Intune quiet: no running time in the list when nothing was measured (was 5 h)");
            T.Check(busy.State == State.Installing && busy.Duration(now) == TimeSpan.FromMinutes(30) && busy.StateText == "In progress", "Intune quiet: 30 minutes without news is still installing");
            T.Check(!IntuneNews.IsQuiet(State.Installing, now.AddMinutes(-44), now) && IntuneNews.IsQuiet(State.Installing, now.AddMinutes(-46), now), "Intune quiet: after 45 minutes");
            T.Eq(TimeSpan.FromMinutes(45), IntuneNews.QuietAfter, "Intune quiet: the threshold");
            T.Check(!IntuneNews.IsQuiet(State.Succeeded, now.AddDays(-2), now) && !IntuneNews.IsQuiet(State.Failed, now.AddDays(-2), now), "Intune quiet: a final deployment is never quiet");
            string line = IntuneNews.Line(start, now);
            T.Check(line.StartsWith("No news from Intune since " + OffTime.At(start, now) + ". Intune reports Autopilot deployments late, sometimes only when they end.", StringComparison.Ordinal), "Intune quiet: the line: " + line);
        }

        static Engine Open(Tenant g, string id, DateTime nowUtc)
        {
            IntuneCatalog c = new IntuneCatalog(g);
            c.Clock = delegate { return nowUtc; };
            RemoteDeployment pick = null;
            foreach (RemoteDeployment d in c.List(nowUtc.AddDays(-30))) if (d.Key == id) pick = d;
            T.Check(pick != null, "Intune: listed " + id);
            if (pick == null) return null;
            Engine e = Engine.ForRemote(c.Open(pick), pick);
            return e;
        }

        static void QuietFeed()
        {
            DateTime now = Whole(DateTime.UtcNow), start = now.AddHours(-5).AddMinutes(-2);
            Tenant g = new Tenant();
            g.Events.Add(Record("e1", "ADATUM-62132", "4062-8647", start, start, "inProgress", "inProgress", "inProgress"));
            Engine e = Open(g, "e1", now);
            e.Apply(e.Poll());
            Session s = e.S;
            T.Check(e.NewsStopped && e.News.Quiet && e.News.Newer == null, "Intune quiet feed: the window knows Intune is quiet");
            T.Eq(start, e.News.LastUtc, "Intune quiet feed: the last news is the start, as Intune has nothing later");
            T.Eq(start, e.Now, "Intune quiet feed: the clocks stop at the last news");
            Item dev = s.Find("intune:devicesetup");
            T.Check(dev != null && dev.State == State.Installing, "Intune quiet feed: device setup keeps what Intune says");
            T.Eq((TimeSpan?)TimeSpan.Zero, dev != null ? dev.Duration(e.Now) : null, "Intune quiet feed: no running clock of five hours");
            T.Eq(0.0, OverallProgress.Percent(s, e.Now, null), "Intune quiet feed: no made-up percent (was 90 %)");
            HeroText h = HeroText.From(e.News, s.FirstUtc, now);
            T.Check(h != null && h.StateWords == "Not known" && h.NoNumber && !h.Over, "Intune quiet feed: the overall card says not known, without a percent or 'taking longer'");
            T.Check(h != null && h.Lead == "No news from Intune since " + OffTime.At(start, now) && h.Details[0] == IntuneNews.Late, "Intune quiet feed: the card's lines");
            T.Check(h != null && h.Foot.Contains("5 h 02 min ago"), "Intune quiet feed: the card says how long ago it started: " + (h != null ? h.Foot : ""));
            T.Check(HeroText.From((RemoteNews)null, null, now) == null && HeroText.From(new RemoteNews(), null, now) == null, "Intune quiet feed: no card words when the clocks run");
            T.Check(g.ListReads >= 2, "Intune quiet feed: the feed looked through the list once for a newer deployment");

            // Intune comes back: the deployment moves on, and the clocks run again.
            g.Events[0]["eventDateTime"] = Iso(now.AddMinutes(-1));
            e.Apply(e.Poll());
            T.Check(!e.NewsStopped && !e.News.Quiet, "Intune quiet feed: news again, the clocks run again");
            T.Check(e.Now > now.AddMinutes(-1), "Intune quiet feed: the clock is the real one again");
        }

        static void NewsFromChange()
        {
            DateTime now = Whole(DateTime.UtcNow), start = now.AddHours(-2);
            Tenant g = new Tenant();
            g.Events.Add(Record("e1", "PC1", "S1", start, start, "inProgress", "inProgress", "inProgress"));
            IntuneFeed f = new IntuneFeed(g, "e1");
            Batch b1 = f.Read(now.AddMinutes(-50));
            T.Check(b1.News != null && b1.News.Quiet, "Intune news: quiet at the first read");
            // Intune changes a status without moving eventDateTime: that is news, from when it was seen.
            g.Events[0]["deviceSetupStatus"] = "success";
            g.Events[0]["deviceSetupDuration"] = "PT20M";
            Batch b2 = f.Read(now.AddMinutes(-10));
            T.Check(b2.News != null && !b2.News.Quiet && b2.News.LastUtc == now.AddMinutes(-10), "Intune news: a changed status is news when it is seen");
            Batch b3 = f.Read(now.AddMinutes(40));
            T.Check(b3.News != null && b3.News.Quiet && b3.News.LastUtc == now.AddMinutes(-10), "Intune news: quiet again 50 minutes later");
            Dictionary<string, object> e = Record("e2", "PC2", "S2", start, start, "inProgress", "success", "inProgress");
            e["deviceSetupDuration"] = "PT30M";
            T.Eq(start.AddMinutes(30), IntuneNews.Last(e, null, now), "Intune news: the end of device setup is news");
            List<Dictionary<string, object>> det = new List<Dictionary<string, object>>();
            det.Add(new Dictionary<string, object> { { "id", "p1" }, { "lastReportedDateTime", Iso(start.AddMinutes(50)) } });
            T.Eq(start.AddMinutes(50), IntuneNews.Last(e, det, now), "Intune news: an app reported is news");
            det[0]["lastReportedDateTime"] = Iso(now.AddDays(3));
            T.Eq(now, IntuneNews.Last(e, det, now), "Intune news: a time in the future is not later than now");
        }

        static void Replaced()
        {
            DateTime now = Whole(DateTime.UtcNow);
            List<RemoteDeployment> l = new List<RemoteDeployment>();
            l.Add(IntuneCatalog.ToDeployment(Record("old", "ADATUM-62132", "4062-8647", now.AddHours(-5), now.AddHours(-5), "inProgress", "inProgress", "inProgress")));
            l.Add(IntuneCatalog.ToDeployment(Record("new", "", "4062-8647", now.AddMinutes(-20), now.AddMinutes(-1), "inProgress", "inProgress", "notAttempted")));
            l.Add(IntuneCatalog.ToDeployment(Record("done", "ADATUM-62132", "4062-8647", now.AddHours(-9), now.AddHours(-8), "failure", "failure", "notAttempted")));
            Dictionary<string, object> byId = Record("byid", "PC-A", "", now.AddHours(-3), now.AddHours(-3), "inProgress", "inProgress", "inProgress");
            byId["deviceId"] = "11111111-2222-3333-4444-555555555555";
            Dictionary<string, object> byId2 = Record("byid2", "PC-B", "", now.AddMinutes(-5), now.AddMinutes(-1), "inProgress", "inProgress", "inProgress");
            byId2["deviceId"] = "11111111-2222-3333-4444-555555555555";
            Dictionary<string, object> other = Record("other", "ADATUM-62132", "9999-0000", now.AddMinutes(-10), now.AddMinutes(-1), "inProgress", "inProgress", "inProgress");
            l.Add(IntuneCatalog.ToDeployment(byId));
            l.Add(IntuneCatalog.ToDeployment(byId2));
            l.Add(IntuneCatalog.ToDeployment(other));
            List<RemoteDeployment> shown = IntuneNews.Shape(l, now);
            RemoteDeployment old = null, nw = null, done = null, a = null, oth = null;
            foreach (RemoteDeployment d in shown)
            {
                if (d.Key == "old") old = d;
                if (d.Key == "new") nw = d;
                if (d.Key == "done") done = d;
                if (d.Key == "byid") a = d;
                if (d.Key == "other") oth = d;
            }
            T.Check(old != null && old.Replaced && old.State == State.Unknown && old.StateText.StartsWith(OverviewModel.ReplacedText, StringComparison.Ordinal), "Intune replaced: the old record of the same serial number is replaced");
            T.Check(old != null && !States.IsActive(old.State), "Intune replaced: it does not count as deploying");
            T.Check(nw != null && !nw.Replaced && nw.State == State.Installing, "Intune replaced: the new record is the device now");
            T.Check(done == null, "Intune replaced: an older one that ended is left out, as before");
            T.Check(a != null && a.Replaced, "Intune replaced: the same Intune device ID, without a serial number");
            T.Check(oth != null && !oth.Replaced, "Intune replaced: the same name with another serial number is another device");
            T.Check(IntuneNews.ReplacedLine(nw, now).StartsWith(OverviewModel.ReplacedText + ": the device started again at", StringComparison.Ordinal), "Intune replaced: the line");

            // In the catalog: the list a technician sees, running ones first and the replaced one after them.
            Tenant g = new Tenant();
            g.Events.Add(Record("old", "ADATUM-62132", "4062-8647", now.AddHours(-5), now.AddHours(-5), "inProgress", "inProgress", "inProgress"));
            g.Events.Add(Record("new", "", "4062-8647", now.AddMinutes(-20), now.AddMinutes(-1), "inProgress", "inProgress", "notAttempted"));
            IntuneCatalog c = new IntuneCatalog(g);
            c.Clock = delegate { return now; };
            List<RemoteDeployment> list = c.List(now.AddDays(-30));
            T.Check(list.Count == 2 && list[0].Key == "new" && list[1].Replaced, "Intune replaced: the catalog marks it, and lists the running one first");
        }

        static void ReplacedFeed()
        {
            DateTime now = Whole(DateTime.UtcNow);
            Tenant g = new Tenant();
            g.Events.Add(Record("old", "ADATUM-62132", "4062-8647", now.AddHours(-5), now.AddHours(-5), "inProgress", "inProgress", "inProgress"));
            IntuneFeed f = new IntuneFeed(g, "old");
            Batch b = f.Read(now.AddHours(-4));
            T.Check(b.News != null && b.News.Newer == null, "Intune replaced feed: no newer deployment yet");
            g.Events.Add(Record("new", "", "4062-8647", now.AddMinutes(-20), now.AddMinutes(-1), "inProgress", "inProgress", "notAttempted"));
            int reads = g.ListReads;
            b = f.Read(now.AddHours(-4).AddMinutes(1));
            T.Eq(reads, g.ListReads, "Intune replaced feed: the list is not read on every read");
            b = f.Read(now);
            T.Check(b.News != null && b.News.Newer != null && b.News.Newer.Key == "new" && b.News.Stopped, "Intune replaced feed: a quiet deployment finds the newer one");
            HeroText h = HeroText.From(b.News, now.AddHours(-5), now);
            T.Check(h != null && h.StateWords == "Replaced" && h.Lead == OverviewModel.ReplacedText, "Intune replaced feed: the overall card says replaced");
            T.Check(b.News.Newer.Device == "Serial 4062-8647", "Intune replaced feed: the newer one without a name is named by its serial number");
        }

        static Session Watch(Dictionary<string, object> ev)
        {
            Session s = new Session();
            s.Mode = Modes.Intune;
            new Tracker(s).ApplyAll(IntuneFeed.Map(ev, new List<Dictionary<string, object>>(), DateTime.UtcNow, new SnapshotDiff()).Obs);
            return s;
        }

        static void Parts()
        {
            DateTime now = Whole(DateTime.UtcNow), start = now.AddMinutes(-28);
            Session s = Watch(Record("e1", "PC1", "S1", start, start, "inProgress", "inProgress", "inProgress"));
            Item acc = s.Find("intune:accountsetup"), dev = s.Find("intune:devicesetup");
            T.Check(acc != null && acc.State == State.Pending, "Intune parts: account setup waits while device setup runs, whatever Intune says");
            T.Check(dev != null && dev.State == State.Installing, "Intune parts: device setup runs");
            T.Check(s.Find("intune:deployment") == null, "Intune parts: no third row that says the same as the phase");
            T.Eq(2, s.Items.Count, "Intune parts: two items, the parts of the deployment");

            Dictionary<string, object> e = Record("e2", "PC1", "S1", start, now.AddMinutes(-1), "inProgress", "success", "inProgress");
            e["deviceSetupDuration"] = "PT15M";
            s = Watch(e);
            acc = s.Find("intune:accountsetup");
            T.Check(acc != null && acc.State == State.Installing && acc.StartUtc == start.AddMinutes(15), "Intune parts: account setup runs once device setup ended, from its end");

            s = Watch(Record("e3", "PC1", "S1", start, start, "inProgress", "", ""));
            Item whole = s.Find("intune:deployment");
            T.Check(whole != null && whole.State == State.Installing && s.Items.Count == 1, "Intune parts: without parts the deployment is the item, so the window is never empty");

            e = Record("e4", "PC1", "S1", start, now, "failure", "inProgress", "notAttempted");
            e["deploymentEndDateTime"] = Iso(now);
            e["enrollmentFailureDetails"] = "The ESP timed out.";
            s = Watch(e);
            whole = s.Find("intune:deployment");
            dev = s.Find("intune:devicesetup");
            T.Check(whole != null && whole.State == State.Failed, "Intune parts: a failure the parts do not show is an item");
            T.Check(dev != null && dev.State == State.Unknown && !States.IsActive(dev.State), "Intune parts: a part left in progress by an ended deployment is not known, not running");

            e = Record("e5", "PC1", "S1", start, now, "failure", "failure", "notAttempted");
            e["deploymentEndDateTime"] = Iso(now);
            e["deviceSetupDuration"] = "PT25M";
            e["enrollmentFailureDetails"] = "Device setup failed: the app Contoso VPN returned 0x80070643.";
            s = Watch(e);
            dev = s.Find("intune:devicesetup");
            T.Check(s.Find("intune:deployment") == null, "Intune parts: a failed part tells the failure: no row for the deployment");
            bool told = false;
            if (dev != null) foreach (TEvent x in dev.Events) if (x.Text.Contains("0x80070643")) told = true;
            T.Check(dev != null && dev.State == State.Failed && told, "Intune parts: the failure details go with the part that failed");
        }

        static void Percent()
        {
            DateTime now = Whole(DateTime.UtcNow), start = now.AddMinutes(-28);
            Session s = Watch(Record("e1", "PC1", "S1", start, start, "inProgress", "inProgress", "inProgress"));
            T.Eq(0.0, OverallProgress.Percent(s, now, null), "Intune percent: none of the parts done is 0 %, not 90 %");
            Dictionary<string, object> e = Record("e2", "PC1", "S1", start, now, "inProgress", "success", "inProgress");
            e["deviceSetupDuration"] = "PT15M";
            s = Watch(e);
            T.Eq(50.0, OverallProgress.Percent(s, now, null), "Intune percent: one of two parts done");

            // An agent or SCCM session still counts the time a running item has run.
            Session a = new Session();
            a.Mode = Modes.Agent;
            Obs o = new Obs();
            o.TimeUtc = now.AddMinutes(-10);
            o.ItemKey = "app";
            o.ItemName = "Contoso App";
            o.ItemKind = Kinds.Win32App;
            o.PhaseKey = Phases.IntuneApps;
            o.State = State.Installing;
            new Tracker(a).ApplyAll(new List<Obs> { o });
            T.Check(OverallProgress.Percent(a, now, null) > 0, "Intune percent: an agent session is unchanged, time-weighted");
            a.Mode = Modes.Sccm;
            T.Check(OverallProgress.Percent(a, now, null) > 0, "Intune percent: an SCCM session is unchanged, time-weighted");
        }

        static void Names()
        {
            T.Eq("Serial 4062-8647", IntuneCatalog.Name("", "4062-8647", "c77f1175-0534-4912-90e4-a78b0b98c862"), "Intune name: no name yet, the serial number");
            T.Eq("Serial 4062-8647", IntuneCatalog.Name("c77f1175-0534-4912-90e4-a78b0b98c862", "4062-8647", "x"), "Intune name: a GUID is not a name");
            T.Eq("ADATUM-62132", IntuneCatalog.Name("ADATUM-62132", "4062-8647", "x"), "Intune name: the name in Intune");
            T.Eq("c77f1175-0534-4912-90e4-a78b0b98c862", IntuneCatalog.Name(null, null, "c77f1175-0534-4912-90e4-a78b0b98c862"), "Intune name: nothing else, the ID");
            Dictionary<string, object> nameless = Record("e1", null, "4062-8647", DateTime.UtcNow.AddMinutes(-5), DateTime.UtcNow.AddMinutes(-1), "inProgress", "inProgress", "notAttempted");
            nameless.Remove("managedDeviceName");
            T.Eq("Serial 4062-8647", IntuneCatalog.ToDeployment(nameless).Device, "Intune name: a record without the field");

            // The title follows when Intune names the device.
            DateTime now = Whole(DateTime.UtcNow);
            Tenant g = new Tenant();
            g.Events.Add(Record("e1", "", "4062-8647", now.AddMinutes(-10), now.AddMinutes(-1), "inProgress", "inProgress", "notAttempted"));
            Engine e = Open(g, "e1", now);
            e.Apply(e.Poll());
            T.Eq("Serial 4062-8647", e.S.Computer, "Intune name: the window shows the serial number first");
            g.Events[0]["managedDeviceName"] = "ADATUM-62132";
            e.Apply(e.Poll());
            T.Eq("ADATUM-62132", e.S.Computer, "Intune name: and the name when it comes");
        }

        // A realistic finished deployment, as Graph returns it: durations, result and the apps and policies.
        static void Finished()
        {
            DateTime now = Whole(DateTime.UtcNow), start = now.AddHours(-3);
            Dictionary<string, object> e = Record("f1", "ADATUM-62140", "4062-8647-0001", start, start.AddMinutes(47), "success", "success", "success");
            e["deviceSetupDuration"] = "PT31M12S";
            e["accountSetupDuration"] = "PT15M40S";
            e["deploymentTotalDuration"] = "PT46M52S";
            e["deploymentEndDateTime"] = Iso(start.AddMinutes(47));
            e["enrollmentType"] = "azureADJoinedWithAutopilotProfile";
            e["windows10EnrollmentCompletionPageConfigurationDisplayName"] = "Contoso ESP";
            Tenant g = new Tenant();
            g.Events.Add(e);
            List<Dictionary<string, object>> det = new List<Dictionary<string, object>>();
            det.Add(new Dictionary<string, object> { { "id", "3f8a2c1e-5b6d-4a7e-9c21-7d4e5f6a8b01" }, { "displayName", "Microsoft 365 Apps for enterprise" }, { "policyType", "application" }, { "complianceStatus", "installed" }, { "trackedOnEnrollmentStatus", true }, { "lastReportedDateTime", Iso(start.AddMinutes(25)) }, { "errorCode", 0L } });
            det.Add(new Dictionary<string, object> { { "id", "c0000001-0000-4000-8000-000000000001" }, { "displayName", "Contoso security baseline" }, { "policyType", "configurationPolicy" }, { "complianceStatus", "compliant" }, { "trackedOnEnrollmentStatus", true }, { "lastReportedDateTime", Iso(start.AddMinutes(4)) }, { "errorCode", 0L } });
            det.Add(new Dictionary<string, object> { { "id", "a1c47e92-0d3b-4f5e-8a6c-2b9d1e4f7a02" }, { "displayName", "Contoso VPN Client" }, { "policyType", "application" }, { "complianceStatus", "error" }, { "trackedOnEnrollmentStatus", false }, { "lastReportedDateTime", Iso(start.AddMinutes(40)) }, { "errorCode", (long)unchecked((int)0x80070643) } });
            g.Details["f1"] = det;
            Engine en = Open(g, "f1", now);
            en.Apply(en.Poll());
            Session s = en.S;
            T.Check(!en.NewsStopped, "Intune finished: a finished deployment is never quiet");
            Item dev = s.Find("intune:devicesetup"), acc = s.Find("intune:accountsetup");
            T.Check(dev != null && dev.State == State.Succeeded && dev.Duration(now) == new TimeSpan(0, 31, 12), "Intune finished: device setup took 31 min 12 s");
            T.Check(acc != null && acc.State == State.Succeeded && acc.Duration(now) == new TimeSpan(0, 15, 40), "Intune finished: account setup took 15 min 40 s");
            T.Check(s.Find("intune:deployment") == null, "Intune finished: the parts tell it, no third row");
            T.Eq("Succeeded", s.GetInfo("Deployment state"), "Intune finished: the result");
            Item m365 = null, vpn = null, baseline = null;
            foreach (Item i in s.Items)
            {
                if (i.Name == "Microsoft 365 Apps for enterprise") m365 = i;
                if (i.Name == "Contoso VPN Client") vpn = i;
                if (i.Name == "Contoso security baseline") baseline = i;
            }
            T.Check(m365 != null && m365.State == State.Succeeded && m365.PhaseKey == "intune:esp-apps", "Intune finished: an app the ESP waited for, installed");
            T.Check(baseline != null && baseline.State == State.Succeeded && baseline.PhaseKey == "intune:esp-policies", "Intune finished: a policy, applied");
            T.Check(vpn != null && vpn.State == State.Failed && vpn.ExitCode == unchecked((int)0x80070643), "Intune finished: a failed app with its error: " + (vpn != null ? vpn.State + " " + vpn.ExitCode : "none"));
            T.Eq(5, s.Items.Count, "Intune finished: two parts and three apps and policies");
            DeploymentEstimate est = DeploymentEstimate.Make(s, en.Now, TimeSpan.Zero, null);
            T.Check(est == null, "Intune finished: no time left");
        }

        static void Detail()
        {
            DateTime now = Whole(DateTime.UtcNow);
            Item i = new Item();
            i.Key = "x";
            i.State = State.Installing;
            i.StartUtc = now.AddMinutes(-24);
            i.LastUtc = now.AddMinutes(-24);
            string a = DetailClock.Stamp(i, now), b = DetailClock.Stamp(i, now.AddMinutes(4).AddSeconds(30));
            T.Check(a != b && b.StartsWith("28 min 30 s", StringComparison.Ordinal), "Detail: the pane is drawn again when its running time changes, so it agrees with the list");
            i.State = State.Succeeded;
            i.EndUtc = now;
            T.Eq("", DetailClock.Stamp(i, now.AddHours(1)), "Detail: a finished item does not change with the clock");
            T.Eq("Last news from Intune", DetailClock.LastLabel(Modes.Intune), "Detail: Intune is a report, not a device heard from");
            T.Eq("Last heard of", DetailClock.LastLabel(Modes.Agent), "Detail: the agent and the others as before");
        }
    }
}
