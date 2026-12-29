namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    // 3.1.6: the phones the person moves past, true statuses in the diagnostics, and reading before the end of a wait.
    public static class V316IntuneMobileTests
    {
        static readonly DateTime Now = V314MobData.Start;

        public static void Run()
        {
            Passed();
            TrueStatus();
            LongWait();
            TryNow();
            UserPages();
            NoRole();
            ListDiag();
            Wiring();
        }

        static int ended, dropped;
        static MobileDetail last;

        static void Ask(V314MobData x, MobileDevice d)
        {
            x.Reader.Ask(d, false, delegate (MobileDetail m) { last = m; }, delegate (bool ok) { if (ok) ended++; else dropped++; });
        }

        static void Passed()
        {
            V314MobData x = new V314MobData();
            List<MobileDevice> phones = new List<MobileDevice>();
            ended = dropped = 0;
            for (int i = 0; i < 30; i++)
            {
                MobileDevice d = V314MobData.Phone("a" + i.ToString("00"), "CON-IPH-" + i);
                phones.Add(d);
                Ask(x, d);
                x.Reader.Step();
            }
            T.Eq(2, x.Reader.Waiting, "passed: only the newest phone and the one before are still read");
            int before = x.Asked.Count;
            x.Reader.Drain();
            T.Check(x.Asked.Count - before <= 2, "passed: at most their two reports go out, not 30: " + (x.Asked.Count - before));
            T.Check(ended == 2 && dropped == 28, "passed: the others were told once that they are not read on: " + ended + "/" + dropped);
            // One of them is opened again: it goes on where it stopped.
            int apps = x.Count(V314MobData.Apps);
            Ask(x, phones[3]);
            x.Reader.Drain();
            T.Check(x.Count(V314MobData.Apps) == apps && !MobileSteps.Unfinished(x.Reader.Kept(phones[3].Id)), "passed: opened again, only what is missing is read");
            // Phones that sleep for a wait are not touched by this.
            x = new V314MobData();
            x.WaitOnce[V314MobData.Apps] = 60;
            Ask(x, phones[0]);
            x.Reader.Drain();
            for (int i = 1; i < 4; i++) { Ask(x, phones[i]); x.Reader.Step(); }
            T.Check(x.Reader.NextDueUtc.HasValue, "passed: a phone that waits for Microsoft Graph keeps its place");
        }

        static void TrueStatus()
        {
            // A gateway that gave up, sent alone and inside a batch.
            V310FakeGraph g = new V310FakeGraph();
            g.BatchRefused = true;
            g.OnGet = delegate (string url) { throw new GraphWaitException("x", 504, Now.AddSeconds(10), TimeSpan.FromSeconds(10)); };
            g.OnPost = delegate (string url, string body) { throw new GraphWaitException("x", 503, Now.AddSeconds(10), TimeSpan.FromSeconds(10)); };
            GraphMobileSource s = new GraphMobileSource(g);
            s.Clock = delegate { return Now; };
            MobileDevice p = V314MobData.Phone("b01", "CON-IPH-1");
            MobileDetail d = s.ReadDetail(p);
            string copy = MobileDiag.Copy(d.Diag);
            T.Check(copy.Contains("HTTP 504") && !copy.Contains("HTTP 429"), "status: 504 is copied as 504: " + copy);
            T.Check(copy.Contains("Profiles report | POST /deviceManagement/reports/getConfigurationPoliciesReportForDevice | HTTP 503"), "status: and 503 as 503");
            MobileViewModel m = V314MobData.Model(Now, p);
            m.SetDetail(p.Id, d);
            string said = V314MobData.Section(m.Detail(p.Id), "compliance").Status;
            T.Check(said.StartsWith("Microsoft Graph did not answer in time.", StringComparison.Ordinal), "status: the section does not say that Graph asked to wait: " + said);
            GraphClient c = GraphClient.ForTest(null, delegate (string url, string token, string body, out int st, out string ra) { st = 504; ra = null; return new Dictionary<string, object>(); });
            c.Gate.Clock = delegate { return Now; };
            s = new GraphMobileSource(c);
            s.Clock = delegate { return Now; };
            copy = MobileDiag.Copy(s.ReadDetail(p).Diag);
            T.Check(copy.Contains("HTTP 504") && !copy.Contains("HTTP 429"), "status: the same through the sign-in, for every line: " + copy);
        }

        static void LongWait()
        {
            V314MobData x = new V314MobData();
            x.WaitFor[V314MobData.Apps] = 900;
            MobileDevice d = V314MobData.Phone("a01", "CON-IPH-0142");
            Ask(x, d);
            x.Reader.Drain();
            T.Check(!x.Reader.NextDueUtc.HasValue && last.Parts.Apps.WaitUntilUtc == Now.AddSeconds(900), "long wait: 15 minutes are kept, and not slept for");
            MobileViewModel m = V314MobData.Model(x.Clock, d);
            m.SetDetail(d.Id, last);
            T.Eq("Microsoft Graph asked to wait until 14:15. Refresh this reads it now.", V314MobData.Section(m.Detail(d.Id), "apps").Status, "long wait: the time and the button");
            m.Tried(d.Id, x.Clock);
            x.Clock = Now.AddMinutes(5);
            T.Check(!m.MayReadAgain(d.Id, x.Clock) && m.MayTryNow(d.Id, x.Clock), "long wait: not by itself, but with the button");
            T.Check(!m.MayTryNow(d.Id, Now.AddSeconds(20)) && !m.MayTryNow(d.Id, Now.AddMinutes(16)), "long wait: not twice in 30 seconds, and after the wait it is a plain read");
            int before = x.Count(V314MobData.Apps);
            x.WaitFor.Clear();
            T.Check(x.Source.TryNow(), "long wait: the button lifts the hold");
            Ask(x, d);
            x.Reader.Drain();
            T.Check(x.Count(V314MobData.Apps) == before + 1 && last.Parts.Apps.State == MobilePartState.Read && x.Count(V314MobData.Compliance) == 1, "long wait: only the apps are asked for");
        }

        static void TryNow()
        {
            V314MobData x = new V314MobData();
            x.WaitOnce[V314MobData.Apps] = 120;
            MobileDevice d = V314MobData.Phone("a01", "CON-IPH-0142");
            Ask(x, d);
            x.Reader.Drain();
            T.Check(x.Reader.NextDueUtc == Now.AddSeconds(120) && !x.Reader.TryNow("other"), "button: the phone sleeps for the wait");
            x.Clock = Now.AddSeconds(40);
            T.Check(x.Source.TryNow() && x.Reader.TryNow(d.Id), "button: it is woken");
            x.Reader.Drain();
            T.Check(last.Parts.Apps.State == MobilePartState.Read && x.Count(V314MobData.Apps) == 2, "button: and read");
        }

        static void UserPages()
        {
            MobileDevice p = V314MobData.Phone("a01", "CON-IPH-0142");
            int lists = 0;
            V310FakeGraph g = new V310FakeGraph();
            g.OnGet = delegate (string url)
            {
                if (url.Contains(V314MobData.Apps + "/")) throw V310FakeGraph.Status(404, "Not found");
                if (!url.Contains(V314MobData.Apps)) return SetupJson.Obj("value", new List<object>());
                lists++;
                bool there = url.Contains("page=2");
                Dictionary<string, object> d = SetupJson.Obj("value", SetupJson.List(SetupJson.Obj("managedDeviceIdentifier", there ? p.Id : "00000000-0000-0000-0000-0000000000ff",
                    "mobileAppList", SetupJson.List(SetupJson.Obj("applicationId", "a1", "displayName", "Contoso Mail", "mobileAppIntent", "requiredInstall", "installState", "installed")))));
                d["@odata.nextLink"] = V310FakeGraph.Beta + "/users/u" + V314MobData.Apps + "?page=" + lists;
                return d;
            };
            g.OnPost = delegate (string url, string body) { return V314MobData.Table(0); };
            GraphMobileSource s = new GraphMobileSource(g);
            s.Clock = delegate { return Now; };
            MobileDetail got = s.ReadDetail(p);
            T.Check(lists == 3 && got.Apps.Count == 1 && got.Parts.Apps.State == MobilePartState.Read, "user's phones: the entry on the third page is found: " + lists);
            p.Id = "00000000-0000-0000-0000-000000000a02";
            lists = 10;
            s.ReadDetail(p);
            T.Eq(15, lists, "user's phones: at most five pages");
        }

        static void NoRole()
        {
            MobileViewModel m = new MobileViewModel(new MobileVerdicts());
            MobileList l = new MobileList();
            l.NoRole = true;
            m.SetList(l, Now);
            MobileStateCard c = m.Card();
            T.Check(c.Text.Contains("PIM") && c.Buttons.Contains(MobileButtons.ReadAgain) && c.Buttons.Contains(MobileButtons.CopyRequest), "no role: PIM is named, and the page can be read again");
            // A refusal inside a batch counts for the renewal too.
            GraphClient g = GraphClient.Resume(null, null, MobileConsent.ScopesWith(GraphClient.Scope), "refresh", null);
            DateTime clock = Now;
            g.Gate.Clock = delegate { return clock; };
            int renewed = 0;
            g.SendForm = delegate (string url, string form, out int st, out string ra) { st = 200; ra = null; renewed++; return SetupJson.Obj("access_token", "t"); };
            g.SendBody = delegate (string url, string token, string body, out int st, out string ra)
            {
                st = 200; ra = null;
                List<object> answers = new List<object>();
                foreach (object o in (List<object>)((Dictionary<string, object>)ImeJson.Parse(body))["requests"])
                    answers.Add(SetupJson.Obj("id", ((Dictionary<string, object>)o)["id"], "status", 403L, "body", SetupJson.Obj("error", SetupJson.Obj("code", "Forbidden", "message", "x"))));
                return SetupJson.Obj("responses", answers);
            };
            GraphMobileSource s = new GraphMobileSource(g);
            s.Clock = delegate { return clock; };
            MobileDevice p = V314MobData.Phone("a01", "CON-IPH-0142");
            s.ReadDetail(p);
            T.Eq(1, renewed, "no role: one token for the first read");
            clock = clock.AddMinutes(2);
            s.ReadDetail(p);
            T.Eq(2, renewed, "no role: the read after a refused batch has a new one");
        }

        static void ListDiag()
        {
            V310FakeGraph g = new V310FakeGraph();
            g.OnGet = delegate (string url)
            {
                return SetupJson.Obj("value", SetupJson.List(
                    SetupJson.Obj("id", "a", "operatingSystem", "iOS", "deviceName", "CON-IPH-1"),
                    SetupJson.Obj("id", "b", "operatingSystem", "Windows", "deviceName", "CON-PC-1")));
            };
            MobileList l = new GraphMobileSource(g).ReadList();
            MobileViewModel m = new MobileViewModel(new MobileVerdicts());
            m.SetList(l, Now);
            MobileDetail d = new MobileDetail();
            d.Device = l.Devices[0];
            m.SetDetail("a", d);
            T.Check(m.CopyDiagnostics("a").EndsWith("The list | 1 request | 2 devices read | 1 phones and tablets shown", StringComparison.Ordinal), "diagnostics: how many devices the filter let through: " + m.CopyDiagnostics("a"));
        }

        static void Wiring()
        {
            string page = File.ReadAllText(Path.Combine("src", "Ui.V3Mobile.cs"));
            T.Check(page.Contains("if (list.ByKey) settle.Start(); else ReadOneIfNeeded(false);") && page.Contains("settle.Interval = 350;") && page.Contains("frozen || settle.Enabled || reading.Contains(id)"), "keys: a phone is read when the keys rest on it");
            T.Check(page.Contains("retry.Tick += Safe.Wrap(delegate { retry.Stop(); if (active) Refresh(true); });") && page.Contains("public override void RefreshNow(bool force) { panel.RefreshNow(); }"), "wait: the timer never lifts a wait, the person does");
            T.Check(page.Contains("if (model.MayTryNow(id, DateTime.UtcNow))"), "wait: Refresh this reads before its end");
        }
    }
}
