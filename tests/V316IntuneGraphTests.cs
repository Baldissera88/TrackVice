namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    // 3.1.6: waits, refusals and true statuses of Microsoft Graph, and the pages of the Autopilot list.
    public static class V316IntuneGraphTests
    {
        static readonly DateTime Now = new DateTime(2026, 12, 29, 12, 0, 0, DateTimeKind.Utc);
        const string Beta = "https://graph.microsoft.com/beta/";

        public static void Run()
        {
            LongWait();
            Growing();
            PersonSooner();
            Denied();
            NoIntune();
            SharedLimit();
            Pages();
            PageFails();
            NoCheaperWay();
            LoadMore();
            StatusesStay();
            Addresses();
            CutLists();
        }

        static GraphClient Client(int status, string retry, string error)
        {
            GraphClient g = GraphClient.ForTest(delegate (string url, string token, out int st, out string ra)
            {
                st = status; ra = retry;
                return error == null ? new Dictionary<string, object>() : (Dictionary<string, object>)ImeJson.Parse(error);
            });
            g.Gate.Clock = delegate { return Now; };
            g.Gate.Sleep = delegate { };
            return g;
        }

        static GraphException Fail(IGraph g, string url)
        {
            try { g.Get(url); return null; }
            catch (GraphException ex) { return ex; }
        }

        static void LongWait()
        {
            GraphWaitException w = Fail(Client(429, "900", null), Beta + "deviceManagement/autopilotEvents") as GraphWaitException;
            T.Check(w != null && w.RetryAfterUtc == Now.AddSeconds(900), "wait: 900 seconds are 15 minutes, not 5");
            T.Eq(TimeSpan.FromHours(24), RetryAfter.ForGraph(429, "999999", Now, 0).Value, "wait: at most a day");
            T.Eq(TimeSpan.FromMinutes(5), RetryAfter.Of(429, "900", Now).Value, "wait: storage is still believed for 5 minutes");
            RefreshCadence c = new RefreshCadence(RefreshKind.List, Modes.Intune, RefreshMode.Automatic);
            c.Read(false, Now);
            c.Throttled(w.RetryAfter, Now);
            T.Eq(TimeSpan.FromMinutes(15), c.Next(Now, true, true, null).Value, "wait: the timer of the list keeps it, beyond its own longest wait");
            c.Lift();
            T.Check(c.Next(Now, true, true, null).Value < TimeSpan.FromMinutes(3), "wait: lifted by the person");
            string line = GraphClientErrors.WaitLine(w, null);
            T.Check(line.Contains("HTTP 429") && line.Contains(Now.AddSeconds(900).ToLocalTime().ToString("HH:mm")) && line.Contains("Refresh tries now"), "wait: the line has the time and the way to try sooner: " + line);
        }

        static void Growing()
        {
            int[] want = { 30, 60, 120, 240, 300, 300 };
            for (int i = 0; i < want.Length; i++) T.Eq(want[i], (int)RetryAfter.ForGraph(429, null, Now, i).Value.TotalSeconds, "no time given: wait " + (i + 1) + " in a row");
            T.Eq(7, (int)RetryAfter.ForGraph(429, "7", Now, 5).Value.TotalSeconds, "a time that is given is not doubled");
            DateTime clock = Now;
            GraphClient g = Client(429, null, null);
            g.Gate.Clock = delegate { return clock; };
            GraphException a = Fail(g, Beta + "x");
            clock = clock.AddMinutes(1);
            GraphException b = Fail(g, Beta + "x");
            T.Check(a.RetryAfter == TimeSpan.FromSeconds(30) && b.RetryAfter == TimeSpan.FromSeconds(60), "the client counts them");
        }

        static void PersonSooner()
        {
            DateTime clock = Now;
            int sent = 0;
            GraphClient g = GraphClient.ForTest(delegate (string url, string token, out int st, out string ra) { sent++; st = 503; ra = "1800"; return new Dictionary<string, object>(); });
            g.Gate.Clock = delegate { return clock; };
            Fail(g, Beta + "x");
            clock = clock.AddMinutes(10);
            GraphWaitException w = Fail(g, Beta + "x") as GraphWaitException;
            T.Check(sent == 1 && w != null && w.Status == 503, "sooner: by itself nothing is sent during the wait, and the status stays the real one");
            T.Check(g.TryNow(), "sooner: the person may");
            Fail(g, Beta + "x");
            T.Eq(2, sent, "sooner: the read is sent");
            clock = clock.AddSeconds(5);
            T.Check(!g.TryNow(), "sooner: not again after five seconds");
            clock = clock.AddSeconds(30);
            T.Check(g.TryNow(), "sooner: after half a minute");
            T.Check(g.TryNow(), "sooner: without a wait Refresh is never held back");
        }

        const string IntuneJson = "{\"error\":{\"code\":\"Forbidden\",\"message\":\"{\\r\\n \\\"_version\\\": 3,\\r\\n \\\"Message\\\": \\\"An error has occurred - Operation ID (for customer support): 00000000-0000-0000-0000-000000000000 - Activity ID: 1\\\"}\"}}";

        static void Denied()
        {
            string[] want =
            {
                "deviceManagement/autopilotEvents?$select=id", "DeviceManagementManagedDevices.Read.All",
                "deviceAppManagement/mobileApps?$select=id", "DeviceManagementApps.Read.All",
                "deviceManagement/deviceHealthScripts", "DeviceManagementScripts.Read.All",
                "deviceManagement/windowsAutopilotDeviceIdentities", "DeviceManagementServiceConfig.Read.All",
                "deviceManagement/managedDevices/1/deviceConfigurationStates", "DeviceManagementConfiguration.Read.All",
            };
            for (int i = 0; i < want.Length; i += 2)
            {
                GraphException ex = Fail(Client(403, null, IntuneJson), Beta + want[i]);
                T.Check(ex.Message.Contains(want[i + 1]) && !ex.Message.Contains("{") && !ex.Message.Contains("An error has occurred") && ex.Message.Contains("HTTP 403"), "403: " + want[i] + ": " + ex.Message);
                T.Check(ex.Raw.Contains("_version") && ex.Request.Contains(want[i]), "403: the raw answer is kept for Copy diagnostics");
            }
            T.Check(!Fail(Client(403, null, IntuneJson), "https://graph.microsoft.com/v1.0/users/x").Message.Contains("DeviceManagement"), "403: no permission is named for a read that is not known");
            GraphClient g = Client(403, null, IntuneJson);
            T.Check(Fail(g, Beta + "deviceManagement/autopilotEvents").Message.Contains("PIM"), "403: with the permission it is the role, and PIM is named");
            string d = GraphClientDiag.Text("Autopilot in Intune", Fail(g, Beta + "deviceManagement/autopilotEvents/00000000-0000-0000-0000-0000000000a1"), Now);
            T.Check(d.Contains("HTTP 403") && d.Contains("/deviceManagement/autopilotEvents/{id}") && d.Contains("_version") && !d.Contains("0000000000a1"), "diagnostics: the real status and the raw answer, without IDs: " + d);
            T.Eq("", GraphClient.Clean("{ \"half\": "), "clean: JSON that is not understood is never shown");
        }

        static void NoIntune()
        {
            const string json = "{\"error\":{\"code\":\"BadRequest\",\"message\":\"{\\\"Message\\\":\\\"Request not applicable to target tenant.\\\"}\"}}";
            int sent = 0;
            GraphClient g = GraphClient.ForTest(delegate (string url, string token, out int st, out string ra) { sent++; st = 400; ra = null; return (Dictionary<string, object>)ImeJson.Parse(json); });
            GraphException ex = Fail(g, Beta + "deviceManagement/managedDevices");
            T.Check(ex.NotForTenant && ex.Message.Contains("no active Intune licence"), "no Intune: a sentence with the next step: " + ex.Message);
            sent = 0;
            MobileCache c = new MobileCache(new GraphMobileSource(g));
            MobileList l = c.ReadList();
            T.Eq(1, sent, "no Intune: the other forms of the request are not tried");
            MobileViewModel m = new MobileViewModel(new MobileVerdicts());
            m.SetList(l, Now);
            T.Check(m.ListIsFresh(Now.AddDays(1)), "no Intune: nothing is read again by itself");
            T.Check(m.Card().Text == GraphClientErrors.NotForTenant && m.ErrorDetails().Contains("Raw answer: "), "no Intune: the card says it, Copy details has the raw answer");
        }

        static void SharedLimit()
        {
            DateTime clock = Now;
            GraphClient g = Client(429, "20", null);
            g.Gate.Clock = delegate { return clock; };
            for (int i = 0; i < 3; i++)
            {
                T.Check(g.SharedLimitText == null, "shared limit: not said after " + i + " waits");
                Fail(g, Beta + "x");
                clock = clock.AddMinutes(5);
            }
            T.Check(g.SharedLimitText != null && g.SharedLimitText.Contains("app registration of your own"), "shared limit: said after three in an hour");
            clock = clock.AddHours(1);
            T.Check(g.SharedLimitText == null, "shared limit: an hour later it is over");
            GraphClient own = new GraphClient("7c1d2e3f-4a5b-4c6d-8e7f-0a1b2c3d4e5f", null);
            for (int i = 0; i < 5; i++) own.NoteThrottled();
            T.Check(own.SharedLimitText == null, "shared limit: not for an app registration of one's own");
        }

        // ---------- the Autopilot list ----------

        sealed class Events : IGraph
        {
            public readonly List<string> Asked = new List<string>();
            public int PageCount = 3, PerPage = 2, FailAt = -1;
            public bool OldestFirst;
            public string State = "inProgress";
            public GraphException Failure = new GraphException("Could not reach graph.microsoft.com: the operation has timed out.");

            public Dictionary<string, object> Get(string url)
            {
                Asked.Add(url);
                int page = url.Contains("page=") ? int.Parse(url.Substring(url.IndexOf("page=", StringComparison.Ordinal) + 5)) : 0;
                if (page == FailAt) throw Failure;
                List<object> rows = new List<object>();
                for (int i = 0; i < PerPage; i++)
                {
                    int n = page * PerPage + i;
                    string at = Now.AddMinutes(OldestFirst ? n - 100000 : -n).ToString("yyyy-MM-ddTHH:mm:ssZ");
                    rows.Add(SetupJson.Obj("id", "e" + n, "managedDeviceName", "CON-PC-" + n, "deviceSerialNumber", "S" + n, "deploymentState", State, "eventDateTime", at, "deploymentStartDateTime", at));
                }
                Dictionary<string, object> d = SetupJson.Obj("value", rows);
                if (page + 1 < PageCount) d["@odata.nextLink"] = Beta + "deviceManagement/autopilotEvents?page=" + (page + 1);
                return d;
            }

            public Dictionary<string, object> Post(string url, string body) { throw new NotSupportedException(); }
        }

        static IntuneCatalog Catalog(Events e, Func<DateTime> clock)
        {
            IntuneCatalog c = new IntuneCatalog(e);
            c.Clock = clock;
            return c;
        }

        static readonly DateTime Ever = Now.AddYears(-1);

        static void Pages()
        {
            DateTime clock = Now;
            Events e = new Events();
            IntuneCatalog c = Catalog(e, delegate { return clock; });
            T.Eq(6, c.List(Ever).Count, "list: every page");
            T.Eq(3, e.Asked.Count, "list: three requests");
            clock = clock.AddMinutes(1);
            e.State = "success";
            List<RemoteDeployment> l = c.List(Ever);
            T.Eq(4, e.Asked.Count, "list: a minute later only the newest page is read");
            T.Eq(2, l.FindAll(delegate (RemoteDeployment d) { return d.State == State.Succeeded; }).Count, "list: its rows are the new ones");
            T.Eq(6, l.Count, "list: the others stay");
            T.Check(c.Pages.Note.Contains("3 pages") && c.Pages.Note.Contains("every 10 min") && c.Pages.Note.Contains("newest page each time"), "list: and that is said: " + c.Pages.Note);
            T.Eq(1, c.List(Now.AddSeconds(-30)).Count, "list: a shorter period needs no other pages");
            clock = clock.AddMinutes(10);
            c.List(Ever);
            T.Eq(3, e.Asked.Count - 5, "list: after ten minutes the whole list");
            clock = clock.AddMinutes(1);
            c.Pages.Ask();
            c.List(Ever);
            T.Eq(11, e.Asked.Count, "list: Refresh reads it whole at once");
            Events one = new Events();
            one.PageCount = 1;
            c = Catalog(one, delegate { return clock; });
            c.List(Ever);
            c.List(Ever);
            T.Check(one.Asked.Count == 2 && c.Pages.Note == null, "list: one page is read each time and needs no words");
        }

        static void NoCheaperWay()
        {
            Events e = new Events();
            e.OldestFirst = true;
            DateTime clock = Now;
            IntuneCatalog c = Catalog(e, delegate { return clock; });
            c.List(Ever);
            clock = clock.AddMinutes(2);
            T.Eq(6, c.List(Ever).Count, "order: not newest first: the kept rows are shown");
            T.Check(e.Asked.Count == 3 && !c.Pages.Sent && !c.Pages.Note.Contains("newest page"), "order: and nothing is read in between: " + c.Pages.Note);
        }

        static void PageFails()
        {
            DateTime clock = Now;
            Events e = new Events();
            e.FailAt = 2;
            IntuneCatalog c = Catalog(e, delegate { return clock; });
            T.Eq(4, c.List(Ever).Count, "page fails: the pages before it stay");
            T.Check(c.Pages.Failed != null && c.Pages.Note.StartsWith("page 3 of the list could not be read", StringComparison.Ordinal) && !c.Pages.Cut, "page fails: and it says which: " + c.Pages.Note);
            e.FailAt = -1;
            clock = clock.AddMinutes(1);
            T.Eq(6, c.List(Ever).Count, "page fails: the next read goes on");
            T.Check(e.Asked.Count == 4 && c.Pages.Failed == null, "page fails: at that page, not at the start");
            // Later, with rows from before: none of them goes when a page fails.
            clock = clock.AddMinutes(11);
            e.FailAt = 1;
            T.Eq(6, c.List(Ever).Count, "page fails: the rows shown before stay");
            e.PageCount = 2;
            e.FailAt = -1;
            clock = clock.AddMinutes(1);
            T.Eq(4, c.List(Ever).Count, "page fails: when the read ends, what is gone from Intune goes");
            e.FailAt = 0;
            clock = clock.AddMinutes(11);
            bool threw = false;
            try { c.List(Ever); }
            catch (GraphException) { threw = true; }
            T.Check(threw && c.Pages.Count == 4, "page fails: the first page: the caller is told, and nothing is lost");
        }

        static void LoadMore()
        {
            DateTime clock = Now;
            Events e = new Events();
            e.PageCount = 5;
            IntuneCatalog c = Catalog(e, delegate { return clock; });
            c.MaxPages = 2;
            T.Eq(4, c.List(Ever).Count, "cut: two pages");
            T.Check(c.Pages.Cut && c.Pages.Note.Contains("first 4 deployments") && c.Pages.Note.Contains("Load more"), "cut: said, with the way on: " + c.Pages.Note);
            c.Pages.More();
            T.Eq(8, c.List(Ever).Count, "cut: Load more reads on");
            T.Eq(4, e.Asked.Count, "cut: without reading the first pages again");
            c.Pages.More();
            T.Check(c.List(Ever).Count == 10 && !c.Pages.Cut, "cut: to the end");
            clock = clock.AddMinutes(11);
            T.Eq(10, c.List(Ever).Count, "cut: what was loaded stays loaded at the next whole read");
            bool cut;
            IntuneCatalog.All(e, 2, out cut);
            T.Check(cut, "cut: All says so");
            string dialog = File.ReadAllText(Path.Combine("src", "Ui.Remote.cs"));
            T.Check(dialog.Contains("bMore.Visible = pages != null && pages.Cut;") && dialog.Contains("p.More(); LoadList();"), "cut: the window has the button");
            T.Check(dialog.Contains("refresher.Done(false, err ?? (pages != null ? pages.Failed : null));"), "page fails: the timer follows its wait");
        }

        // ---------- statuses, addresses, other lists ----------

        const string RemId = "00000000-0000-0000-0000-0000000000d1";

        static Dictionary<string, object> Statuses(string url)
        {
            if (url.Contains("/deviceRunStates"))
            {
                DeviceStatus st = new DeviceStatus();
                st.TimeUtc = Now.AddMinutes(-10);
                st.Parts = "SRN";
                StatusItem i = new StatusItem();
                i.Scope = StatusItem.Device;
                i.Id = new Guid("00000000-0000-0000-0000-0000000000f1");
                i.State = State.Installing;
                st.Items.Add(i);
                st.DeviceApps.Add(State.Installing);
                return SetupJson.Obj("value", SetupJson.List(SetupJson.Obj("id", "x", "lastStateUpdateDateTime", "2026-12-29T11:50:00Z", "preRemediationDetectionScriptOutput", StatusFormat.Encode(st),
                    "managedDevice", SetupJson.Obj("id", "00000000-0000-0000-0000-0000000000e1", "deviceName", "CON-PC-1", "serialNumber", "S1"))));
            }
            Dictionary<string, object> script = SetupJson.Obj("id", RemId, "displayName", StatusScript.Name, "detectionScriptContent", Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(StatusScript.Text)));
            return url.Contains(RemId) ? script : SetupJson.Obj("value", SetupJson.List(script));
        }

        static void StatusesStay()
        {
            DateTime clock = Now;
            V310FakeGraph g = new V310FakeGraph();
            bool down = false;
            g.OnGet = delegate (string url)
            {
                if (!url.Contains("deviceHealthScripts")) return SetupJson.Obj("value", new List<object>());
                if (down) throw V310FakeGraph.Wait(clock.AddMinutes(1), 60);
                return Statuses(url);
            };
            IntuneStatusCatalog c = IntuneStatusCatalog.For(g);
            c.Clock = delegate { return clock; };
            int n = c.List(Ever).Count;
            T.Eq(1, n, "statuses: the device with a status is listed");
            down = true;
            clock = clock.AddMinutes(6);
            T.Eq(1, c.List(Ever).Count, "statuses: a read that fails does not take it away");
            T.Check(c.Warning != null && c.Warning.Contains("not read again"), "statuses: and the line says so: " + c.Warning);
        }

        static void Addresses()
        {
            T.Check(!ExpectedIntune.OfficeAppsUrl.Contains("$select"), "office: productIds is not asked for on the general app type");
            T.Check(IntuneScripts.SearchUrl("Contoso").Contains("$search=") && IntuneScripts.SearchUrl("Contoso").Contains("$count=true"), "groups: $search has its $count");
            T.Check(ExpectedIntune.FindUrl("serialNumber", "1").Contains("/v1.0/") && IntuneLookup.DeviceUrl("CON-PC-1").Contains("/v1.0/"), "devices are found through v1.0");
        }

        sealed class Endless : IGraph
        {
            public Dictionary<string, object> Get(string url)
            {
                return SetupJson.Obj("value", SetupJson.List(SetupJson.Obj("id", Guid.NewGuid().ToString(), "displayName", "Contoso app", "serialNumber", "S1")), "@odata.nextLink", Beta + "next");
            }

            public Dictionary<string, object> Post(string url, string body) { throw new NotSupportedException(); }
        }

        static void CutLists()
        {
            LookupChoice c = new LookupChoice();
            c.Apps = true;
            LookupResult r = IntuneLookup.Run(new Endless(), c, null, Now);
            T.Check(r.Problems.Count == 1 && r.Problems[0] == "Only the first 200 app names were read.", "cut: names: " + string.Join("|", r.Problems.ToArray()));
            bool cut;
            ReadinessCheck.ListIdentities(new Endless(), 5000, out cut);
            T.Check(cut, "cut: Autopilot devices");
            PreflightRun.ReadApps(new Endless(), out cut);
            T.Check(cut, "cut: apps of the pre-flight check");
        }
    }
}
