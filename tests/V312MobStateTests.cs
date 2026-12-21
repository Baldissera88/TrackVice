namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.1.2: the mark and the group of a phone, when a phone and the list are read again, and what stays when a read fails.
    public static class V312MobStateTests
    {
        static readonly DateTime Now = V310ViewData.Now;

        public static void Run()
        {
            Marks();
            AppStands();
            Removals();
            HealthyLine();
            Summaries();
            OldDetails();
            ReadTimes();
            WaitLoop();
            ListKept();
            ListLaterPage();
            ListDue();
        }

        static MobileDevice Dev(string compliance)
        {
            return V310ViewData.Phone("1", "CON-IPH-0142", MobilePlatform.IOS, "iPhone 15", "Anna Hansen", compliance, 2, 90);
        }

        static MobileDetail Read(MobileDevice d, params object[] items)
        {
            MobileDetail x = new MobileDetail();
            x.Device = d;
            x.ReadUtc = Now;
            foreach (object o in items)
            {
                if (o is MobileApp) x.Apps.Add((MobileApp)o);
                else if (o is string) x.Problems.Add((string)o);
                else if (((MobilePolicy)o).Kind == MobilePolicyKind.Compliance) x.Compliance.Add((MobilePolicy)o);
                else x.Profiles.Add((MobilePolicy)o);
            }
            return x;
        }

        static MobileApp App(MobileIntent intent, MobileState state)
        {
            MobileApp a = V310ViewData.App("Contoso Mail", state, null);
            a.Intent = intent;
            return a;
        }

        static void Mark(MobileMark want, string compliance, MobileDetail d, string what)
        {
            MobileVerdict v = MobileJudge.Judge(Dev(compliance), d, Now);
            T.Check(v.Group == MobileGroup.Healthy && v.Mark == want, "mark: " + what + " is " + want + ", got " + v.Group + " " + v.Mark);
            T.Eq(want == MobileMark.Fine, MobileMarks.Symbol(v) == "\u2713" && !MobileMarks.Neutral(v), "mark: " + what + ": green check mark or not");
        }

        static void Marks()
        {
            Mark(MobileMark.Fine, "compliant", Read(null), "everything read");
            Mark(MobileMark.Fine, "configManager", Read(null), "everything read, judged by Configuration Manager");
            Mark(MobileMark.ListOnly, "compliant", null, "the list alone");
            Mark(MobileMark.ListOnly, "configManager", null, "the list alone, Configuration Manager");
            Mark(MobileMark.Partial, "compliant", Read(null, "App status not read."), "a part not read");
            Mark(MobileMark.Partial, "compliant", Read(null, V310ViewData.Policy("Contoso baseline", MobilePolicyKind.Profile, MobilePolicyState.Unknown, null)), "a profile state that is not known");
            foreach (string c in new string[] { "unknown", "", null, "brandNewState" })
            {
                Mark(MobileMark.NoResult, c, null, "no compliance result, list alone");
                Mark(MobileMark.NoResult, c, Read(null), "no compliance result, everything read");
                Mark(MobileMark.NoResult, c, Read(null, "App status not read."), "no compliance result, a part not read");
            }
        }

        static void AppStands()
        {
            MobileVerdict v = MobileJudge.Judge(Dev("compliant"), Read(null, App(MobileIntent.Required, MobileState.Unknown)), Now);
            T.Check(v.Group == MobileGroup.Waiting && v.Reason == "1 app without a status yet." && v.Cause == MobileCause.AppNoStatus, "unknown app: the phone waits, " + v.Reason);
            v = MobileJudge.Judge(Dev("compliant"), Read(null, App(MobileIntent.Available, MobileState.Unknown)), Now);
            T.Eq(MobileMark.Fine, v.Mark, "unknown app: an app that is only available does not count");
            v = MobileJudge.Judge(Dev("compliant"), Read(null, App(MobileIntent.Removal, MobileState.NotInstalled)), Now);
            T.Check(v.Group == MobileGroup.Healthy && v.Mark == MobileMark.Fine, "removal: an app that is gone is fine");
            v = MobileJudge.Judge(Dev("compliant"), Read(null, App(MobileIntent.Removal, MobileState.Installed)), Now);
            T.Eq("1 app pending.", v.Reason, "removal: an app that is still there is pending");
            v = MobileJudge.Judge(Dev("compliant"), Read(null, App(MobileIntent.Removal, MobileState.Failed)), Now);
            T.Check(v.Group == MobileGroup.Attention && v.Reason.StartsWith("Contoso Mail could not be removed.", StringComparison.Ordinal), "removal: one that failed says so: " + v.Reason);
        }

        static void Removals()
        {
            MobileDevice d = Dev("compliant");
            foreach (string s in new string[] { "wipePending|Wipe pending.", "wipeIssued|Wipe pending.", "retirePending|Retire pending.", "retireIssued|Retire pending.", "deletePending|Delete pending." })
            {
                d.Management = s.Split('|')[0];
                MobileVerdict v = MobileJudge.Judge(d, null, Now);
                T.Check(v.Group == MobileGroup.Waiting && v.Reason == s.Split('|')[1] && v.Cause == MobileCause.RemovalPending, "wipe: " + d.Management + " is shown");
            }
            foreach (string s in new string[] { "managed", "wipeCanceled", "retireCanceled", "discovered", "", null })
            {
                d.Management = s;
                T.Eq(MobileGroup.Healthy, MobileJudge.Judge(d, null, Now).Group, "wipe: nothing is pending for " + s);
            }
            Dictionary<string, object> j = SetupJson.Obj("id", "x", "operatingSystem", "iOS", "managementState", "wipePending");
            T.Eq("wipePending", MobileDevices.Parse(j, Now).Management, "wipe: the state comes from the list");
        }

        static MobileViewModel Model()
        {
            MobileViewModel m = new MobileViewModel(null);
            m.Local = delegate (DateTime d) { return d; };
            m.SetList(V310ViewData.List(), Now);
            return m;
        }

        static MobileLine Healthy(MobileViewModel m)
        {
            return m.Entries().Find(delegate (MobileLine l) { return l.IsHeader && l.Group == MobileGroup.Healthy; });
        }

        static void HealthyLine()
        {
            List<MobileVerdict> l = new List<MobileVerdict>();
            for (int i = 0; i < 125; i++) l.Add(MobileJudge.Judge(Dev("compliant"), null, Now));
            for (int i = 0; i < 3; i++) l.Add(MobileJudge.Judge(Dev("compliant"), Read(null, "App status not read."), Now));
            l.Add(MobileJudge.Judge(Dev("compliant"), Read(null), Now));
            T.Eq("125 not opened, 3 partly read", MobileGroups.HealthyLine(l), "healthy: the line of the group");
            T.Eq("", MobileGroups.HealthyLine(l.GetRange(128, 1)), "healthy: no line when everything was read");
            MobileViewModel m = Model();
            T.Check(Healthy(m).Title == "Healthy" && Healthy(m).Line == "3 not opened", "healthy: the page has the name and the line");
            m.SetDetail("7", Read(m.RowOf("7").Device));
            m.SetDetail("8", Read(m.RowOf("8").Device, "App status not read."));
            T.Eq("1 not opened, 1 partly read", Healthy(m).Line, "healthy: opened phones are counted out");
        }

        static void Summaries()
        {
            MobileViewModel m = Model();
            m.SetDetail("7", Read(m.RowOf("7").Device, App(MobileIntent.Required, MobileState.Unknown), App(MobileIntent.Removal, MobileState.NotInstalled), App(MobileIntent.Required, MobileState.NotInstalled),
                V310ViewData.Policy("A", MobilePolicyKind.Compliance, MobilePolicyState.Conflict, null), V310ViewData.Policy("B", MobilePolicyKind.Compliance, MobilePolicyState.NotCompliant, null),
                V310ViewData.Policy("C", MobilePolicyKind.Profile, MobilePolicyState.Unknown, null)));
            MobileDetailView v = m.Detail("7");
            T.Eq("1 not installed, 1 unknown, 1 removed", v.Sections[0].Summary, "summary: apps");
            T.Eq("Unknown", v.Sections[1].Items[0].Status, "summary: a profile state that is not known shows Unknown");
            T.Eq("1 not compliant, 1 with a problem", v.Sections[2].Summary, "summary: a policy in conflict is not called not compliant");
        }

        static void OldDetails()
        {
            MobileViewModel m = Model();
            MobileDetail d = Read(m.RowOf("7").Device, App(MobileIntent.Required, MobileState.Failed));
            m.SetDetail("7", d);
            T.Eq(MobileGroup.Attention, m.RowOf("7").Group, "old: judged on its apps while they are new");
            T.Check(!m.AgeDetails(Now.AddMinutes(9)), "old: nothing changes within ten minutes");
            T.Check(m.AgeDetails(Now.AddMinutes(11)) && !m.AgeDetails(Now.AddMinutes(12)), "old: after that the phone is judged again, once");
            MobileRow r = m.RowOf("7");
            T.Check(r.Group == MobileGroup.Healthy && !r.Verdict.HasDetail && r.Verdict.Stale && r.Verdict.Mark == MobileMark.ListOnly, "old: on the list alone, without the green mark");
            T.Eq("Compliant and checked in. Apps and profiles last read 14:00.", r.Reason, "old: the row says when they were read");
            T.Eq("2 not opened, 1 not read lately", Healthy(m).Line, "old: the group counts it apart");
            m = Model();
            m.SetDetail("7", d);
            m.SetList(V310ViewData.List(), Now.AddMinutes(11));
            T.Check(!m.RowOf("7").Verdict.HasDetail, "old: a new list judges it again too");
            T.Check(m.Detail("7").Sections.Count == 3, "old: what was read can still be looked at");
        }

        static string Fact(MobileDetailView v, string key)
        {
            foreach (KeyValuePair<string, string> f in v.Facts) if (f.Key == key) return f.Value;
            return null;
        }

        static void ReadTimes()
        {
            MobileViewModel m = Model();
            T.Eq(null, Fact(m.Detail("7"), "Details"), "read time: none before the read");
            MobileDetail d = Read(m.RowOf("7").Device);
            d.ReadUtc = Now.AddMinutes(-3);
            d.EnrollmentProfile = "Contoso kiosk";
            m.SetDetail("7", d);
            T.Eq("Apps and profiles read 13:57", Fact(m.Detail("7"), "Details"), "read time: shown in the details");
            T.Check(Fact(m.Detail("7"), "Enrolled").Contains("Contoso kiosk"), "read time: with the enrolment profile of the phone");
            d.Problems.Add("App status not read: HTTP 500.");
            T.Eq("Apps and profiles partly read 13:57", Fact(m.Detail("7"), "Details"), "read time: partly read");
            d.Problems.Add("Settings catalog profiles not read: HTTP 500.");
            T.Eq("Apps and profiles not read, asked for 13:57", Fact(m.Detail("7"), "Details"), "read time: not read");
            T.Eq(MobileViewModel.NotReadText, m.Detail("7").Sections[1].Empty, "read time: no profiles is not 'none assigned' when the report failed");
            d.ReadUtc = Now.AddDays(-1);
            T.Check(Fact(m.Detail("7"), "Details").EndsWith("19 Dec 14:00", StringComparison.Ordinal), "read time: with the day when it is not today");
        }

        sealed class Closed : IMobileSource
        {
            public int Reads;
            public DateTime Clock, Until;
            public MobileList Next;
            public MobileList ReadList() { return Next; }
            public MobileDetail ReadDetail(MobileDevice d)
            {
                Reads++;
                MobileDetail x = new MobileDetail();
                x.Device = d;
                x.ReadUtc = Clock;
                if (Clock < Until) { x.WaitUntilUtc = Until; x.Problems.Add("Compliance not read: Microsoft Graph asked to wait."); }
                else x.Apps.Add(V310ViewData.App("Contoso Mail", MobileState.Installed, null));
                return x;
            }
        }

        // The page as it draws: every draw asks whether the open phone must be read, and every answer draws again.
        static void WaitLoop()
        {
            Closed src = new Closed();
            src.Clock = Now;
            MobileCache cache = new MobileCache(src);
            cache.Clock = delegate { return src.Clock; };
            MobileViewModel m = Model();
            MobileDevice d = m.RowOf("7").Device;
            m.SetDetail("7", cache.ReadDetail(d, false));
            src.Reads = 0;
            src.Clock = Now.AddMinutes(11);
            src.Until = src.Clock.AddMinutes(5);
            int early = 0, later = 0;
            for (int i = 0; i < 4000; i++)
            {
                src.Clock = src.Clock.AddMilliseconds(100);
                if (!m.ShouldRead("7", src.Clock, i % 7 == 0)) continue;
                if (src.Clock < src.Until) early++; else later++;
                m.Tried("7", src.Clock);
                m.SetDetail("7", cache.ReadDetail(d, false));
            }
            T.Eq(1, early, "wait: one attempt while Graph asks to wait, however often the page draws or the person asks");
            T.Check(later >= 1 && later <= 4, "wait: read again when it is over, and not more than every 30 seconds when asked, " + later);
            T.Check(m.DetailOf("7").Apps.Count == 1, "wait: what was read before stays");

            // The time is said in the details.
            m = Model();
            src.Clock = Now;
            MobileDetail w = Read(d, App(MobileIntent.Required, MobileState.Installed));
            w.WaitUntilUtc = Now.AddMinutes(5);
            m.SetDetail("7", w);
            T.Check(m.Detail("7").Note != null && m.Detail("7").Note.Contains("14:05"), "wait: the details say when it is read again");
            // A read that gives nothing at all is not tried again at once.
            m.Tried("8", Now);
            T.Check(!m.ShouldRead("8", Now.AddSeconds(29), true) && m.ShouldRead("8", Now.AddSeconds(31), false), "wait: 30 seconds between two attempts whatever came of the first");
        }

        static MobileList Failure(string why)
        {
            MobileList l = new MobileList();
            l.Problems.Add(GraphMobileSource.ListFailedText + why);
            return l;
        }

        static void ListKept()
        {
            Closed src = new Closed();
            src.Clock = Now;
            MobileCache cache = new MobileCache(src);
            cache.Clock = delegate { return src.Clock; };
            src.Next = V310ViewData.List();
            MobileViewModel m = Model();
            m.SetList(cache.ReadList(), Now);
            m.SetDetail("7", Read(m.RowOf("7").Device));
            src.Clock = Now.AddMinutes(6);
            src.Next = Failure("HTTP 500.");
            MobileList got = cache.ReadList();
            m.SetList(got, src.Clock);
            T.Check(m.Kind == MobilePageKind.Ready && m.Total == 9 && m.DetailOf("7") != null, "failed refresh: the phones and what was read of them stay");
            T.Eq("Could not be read again at " + src.Clock.ToLocalTime().ToString("HH:mm") + ": HTTP 500.", m.PartialLine(), "failed refresh: one line says so");
            T.Eq("Read 14:00", m.ReadLine(), "failed refresh: the read time is that of the phones");
            T.Check(m.ListIsFresh(src.Clock.AddSeconds(59)) && !m.ListIsFresh(src.Clock.AddSeconds(60)), "failed refresh: tried again after a minute");
            src.Clock = src.Clock.AddMinutes(1);
            src.Next = Failure("HTTP 502.");
            got = cache.ReadList();
            T.Check(got.Problems.Count == 1 && got.Problems[0].Contains("502"), "failed refresh: a second failure takes the place of the first");
            src.Next = V310ViewData.List();
            src.Next.ReadUtc = src.Clock;
            m.SetList(cache.ReadList(), src.Clock);
            T.Check(m.PartialLine() == "" && m.ListIsFresh(src.Clock.AddMinutes(4)), "failed refresh: a good read ends it");
            // A refresh the person asked for soon after a good read: the next look tries again, although the kept list is young.
            src.Clock = src.Clock.AddMinutes(1);
            src.Next = Failure("HTTP 500.");
            cache.ReadList(true);
            src.Clock = src.Clock.AddMinutes(1);
            src.Next = V310ViewData.List();
            T.Check(object.ReferenceEquals(src.Next, cache.ReadList()), "failed refresh: a young list does not hide the failure");
            // Refused is not a failure that may pass: it has its card.
            src.Clock = src.Clock.AddMinutes(6);
            src.Next = new MobileList();
            src.Next.NoRole = true;
            src.Next.Problems.Add("Refused.");
            T.Check(cache.ReadList().NoRole, "failed refresh: a refusal still shows its card");
        }

        static void ListLaterPage()
        {
            DateTime clock = Now;
            string fail = null;
            V310FakeGraph g = new V310FakeGraph();
            g.OnGet = delegate (string url)
            {
                if (!url.Contains("PAGE2")) return V310FakeGraph.Json("devices-page1.json");
                if (fail == "500") throw V310FakeGraph.Status(500, "Broken.");
                if (fail == "wait") throw V310FakeGraph.Wait(clock.AddSeconds(90), 90);
                if (fail == "odd") return SetupJson.Obj("odd", 1L);
                return V310FakeGraph.Json("devices-page2.json");
            };
            GraphMobileSource s = new GraphMobileSource(g);
            s.Clock = delegate { return clock; };
            MobileCache cache = new MobileCache(s);
            cache.Clock = s.Clock;
            T.Eq(5, cache.ReadList().Devices.Count, "later page: five phones at first");
            foreach (string f in new string[] { "500", "wait", "odd" })
            {
                fail = f;
                clock = clock.AddMinutes(6);
                MobileList l = cache.ReadList();
                T.Eq(5, l.Devices.Count, "later page " + f + ": the older rest stays");
                T.Eq(clock, l.Devices[0].ReadUtc, "later page " + f + ": what was read is new");
                T.Eq(f == "wait", l.Throttled, "later page " + f + ": waits or not");
                T.Check(l.WaitUntilUtc > clock && l.Problems.Count == 1, "later page " + f + ": one line, and a time to try again");
                if (f != "wait") T.Check(l.Problems[0].StartsWith("Only a part could be read again at ", StringComparison.Ordinal), "later page " + f + ": the words, " + l.Problems[0]);
            }
            fail = null;
            clock = clock.AddMinutes(6);
            MobileList good = cache.ReadList();
            T.Check(good.Problems.Count == 0 && good.WaitUntilUtc == DateTime.MinValue && good.Devices.TrueForAll(delegate (MobileDevice d) { return d.ReadUtc == clock; }), "later page: a whole read replaces all of it");
        }

        static void ListDue()
        {
            // The first read ever fails: the card, and another try after a minute, not after five.
            V310FakeGraph g = new V310FakeGraph();
            g.OnGet = delegate (string url) { throw V310FakeGraph.Status(500, "Broken."); };
            GraphMobileSource s = new GraphMobileSource(g);
            s.Clock = delegate { return Now; };
            MobileViewModel m = new MobileViewModel(null);
            m.SetList(s.ReadList(), Now);
            T.Check(m.Kind == MobilePageKind.Error && m.ListIsFresh(Now.AddSeconds(30)) && !m.ListIsFresh(Now.AddSeconds(61)), "first read failed: tried again after a minute");
        }
    }
}
