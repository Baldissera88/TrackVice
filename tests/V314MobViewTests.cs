namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.1.4: what the Mobile page makes of the phones. A phone silent for more than 30 days is in Not checked in, also when
    // Intune lists it as not compliant; Needs attention shows the phone seen last first; the page says what its numbers count;
    // a phone shows part by part; the demo has the phones and the states to make pictures of it.
    public static class V314MobViewTests
    {
        static readonly DateTime Now = V314MobData.Start;

        public static void Run()
        {
            SilentRule();
            SilentBeatsDetail();
            Order();
            Lines();
            ListAge();
            Demo();
            DemoParts();
            CopyTexts();
            GateOfTheSignIn();
        }

        static MobileDevice Dev(string name, string compliance, double daysSilent)
        {
            MobileDevice d = V314MobData.Phone("a01", name);
            d.Id = "id-" + name;
            d.Compliance = compliance;
            d.EnrolledUtc = Now.AddDays(-700);
            d.LastSyncUtc = Now.AddDays(-daysSilent);
            return d;
        }

        static void SilentRule()
        {
            T.Eq(30, MobileJudge.SilentDays, "silent: the threshold is 30 days, in one place");
            MobileVerdict v = MobileJudge.Judge(Dev("A", "noncompliant", 300), null, Now);
            T.Eq(MobileGroup.Quiet, v.Group, "silent: not compliant and silent for 300 days is Not checked in");
            T.Eq("Not checked in for 300 days. Intune lists it as not compliant.", v.Reason, "silent: the age first, and quietly what Intune lists");
            T.Check(v.SilentNotCompliant && v.Cause == "", "silent: it is counted as not compliant in its group, and has no cause of Needs attention");
            T.Eq(MobileGroup.Quiet, MobileJudge.Judge(Dev("B", "noncompliant", 31), null, Now).Group, "silent: 31 days is over the threshold");
            T.Eq(MobileGroup.Attention, MobileJudge.Judge(Dev("C", "noncompliant", 30), null, Now).Group, "silent: 30 days is not: somebody can still fix that phone");
            T.Eq(MobileGroup.Attention, MobileJudge.Judge(Dev("D", "noncompliant", 9), null, Now).Group, "silent: not compliant and silent for 9 days needs attention, as before");
            T.Eq(MobileGroup.Quiet, MobileJudge.Judge(Dev("E", "compliant", 9), null, Now).Group, "silent: compliant and silent for a week is Not checked in, as before");
            v = MobileJudge.Judge(Dev("F", "compliant", 45), null, Now);
            T.Check(v.Group == MobileGroup.Quiet && v.Reason == "Not checked in for 45 days." && !v.SilentNotCompliant, "silent: a compliant phone says only its age");
            T.Eq("Not checked in for 290 days. Intune lists a compliance conflict.", MobileJudge.Judge(Dev("G", "conflict", 290), null, Now).Reason, "silent: a conflict is said the same way");
            T.Eq("Not checked in for 337 days. Intune lists a compliance error.", MobileJudge.Judge(Dev("H", "error", 337), null, Now).Reason, "silent: and an error");
            MobileDevice never = Dev("I", "noncompliant", 1);
            never.LastSyncUtc = null;
            // (V314RevMobTests has the phones without a check-in time.)
            never.EnrolledUtc = Now.AddDays(-10);
            T.Eq(MobileGroup.Attention, MobileJudge.Judge(never, null, Now).Group, "silent: a phone enrolled lately without a check-in time is judged as before");
        }

        static void SilentBeatsDetail()
        {
            // A phone that was opened and has a failed app, silent for 300 days: nobody can fix it from here.
            MobileDevice d = Dev("A", "noncompliant", 300);
            MobileDetail x = new MobileDetail();
            x.Device = d;
            x.ReadUtc = Now;
            MobileApp a = new MobileApp();
            a.AppId = "a1"; a.Name = "Contoso Mail"; a.Intent = MobileIntent.Required; a.State = MobileState.Failed;
            x.Apps.Add(a);
            MobileVerdict v = MobileJudge.Judge(d, x, Now);
            T.Check(v.Group == MobileGroup.Quiet && v.HasDetail && v.Reason.StartsWith("Not checked in for 300 days.", StringComparison.Ordinal), "silent: a failed app does not bring a silent phone back to Needs attention");
            d.LastSyncUtc = Now.AddDays(-3);
            T.Eq(MobileGroup.Attention, MobileJudge.Judge(d, x, Now).Group, "silent: the same phone seen three days ago needs attention");
        }

        static void Order()
        {
            MobileViewModel m = V314MobData.Model(Now,
                Dev("OLD-25", "noncompliant", 25), Dev("NEW-1H", "noncompliant", 0.04), Dev("MID-3", "noncompliant", 3),
                Dev("GONE-337", "noncompliant", 337), Dev("GONE-40", "compliant", 40), Dev("GONE-9", "compliant", 9), Dev("FINE", "compliant", 0.1));
            List<string> names = m.AllRows.ConvertAll(delegate (MobileRow r) { return r.Name; });
            T.Eq("NEW-1H,MID-3,OLD-25,GONE-9,GONE-40,GONE-337,FINE", string.Join(",", names.ToArray()), "order: in Needs attention and Not checked in the phone seen last is first");
            List<MobileChip> chips = m.Chips();
            T.Check(chips[0].Count == 3 && chips[2].Count == 3 && chips[3].Count == 1, "order: three need attention, three have not checked in");
            List<MobileGroupInfo> g = MobileGroups.Build(m.List.Devices, null, Now);
            T.Eq("NEW-1H", g[0].Entries[0].Device.Name, "order: the groups of the model without a page agree");
            T.Eq("GONE-9", g[1].Entries[0].Device.Name, "order: for Not checked in too");
            T.Eq("last check-in 9 to 337 days ago, 1 not compliant in Intune", g[1].Line, "order: and say how many Intune lists as not compliant");
            // Waiting keeps the longest wait first.
            MobileDevice w1 = Dev("WAIT-2H", "ingraceperiod", 0.08), w2 = Dev("WAIT-2D", "ingraceperiod", 2);
            m = V314MobData.Model(Now, w1, w2);
            T.Eq("WAIT-2D", m.AllRows[0].Name, "order: Waiting keeps the longest wait first");
        }

        static void Lines()
        {
            List<MobileDevice> l = new List<MobileDevice>();
            for (int i = 0; i < 226; i++) l.Add(Dev("GONE-" + i, "noncompliant", 290 + i % 48));
            for (int i = 0; i < 12; i++) l.Add(Dev("BAD-" + i, "noncompliant", i));
            for (int i = 0; i < 250; i++) l.Add(Dev("OK-" + i, "compliant", 0.2));
            MobileViewModel m = V314MobData.Model(Now, l.ToArray());
            List<MobileChip> chips = m.Chips();
            T.Eq(12, chips[0].Count, "lines: of 238 phones that are not compliant, the 12 that still check in need attention");
            T.Eq(226, chips[2].Count, "lines: the 226 that are silent for most of a year are in Not checked in");
            MobileLine head = m.Entries().Find(delegate (MobileLine e) { return e.IsHeader && e.Group == MobileGroup.Quiet; });
            T.Eq("last check-in 290 to 337 days ago, 226 not compliant in Intune", head.Line, "lines: the group says how long and how many are listed as not compliant");
            T.Check(!head.Open, "lines: and stays folded until it is opened");
            MobileLine att = m.Entries().Find(delegate (MobileLine e) { return e.IsHeader && e.Group == MobileGroup.Attention; });
            T.Eq("12 not compliant", att.Line, "lines: Needs attention counts its own");
            string ex = m.ExplainLine();
            T.Check(ex.Contains("silent for more than 30 days") && ex.Contains("cannot become compliant") && ex.Contains("the phone seen last first"), "lines: the line under the chips says the rule and the order: " + ex);
            T.Check(ex.Contains(MobileJudge.SilentDays.ToString()), "lines: with the number of the threshold");
            MobileRow first = m.AllRows[0];
            T.Check(first.Name == "BAD-0" && first.Reason == "Not compliant.", "lines: the first row is the phone seen last");
            MobileRow gone = m.RowOf("id-GONE-0");
            T.Eq("Not checked in for 290 days. Intune lists it as not compliant.", gone.Reason, "lines: a silent phone's row");
            T.Eq(MobileViewModel.NoDetailText, m.NoDetailLine(), "lines: the page says that apps and profiles are read when a phone is opened");
            T.Eq("Intune lists it as not compliant.", gone.CompactReason, "lines: a compact row has the age in its own column, so its reason is what the age does not say");
            T.Eq("Not compliant.", first.CompactReason, "lines: any other row keeps its reason");
            // No phone is opened for the person: nothing is read for a phone they did not ask for.
            m.AutoSelect = false;
            T.Check(m.SelectedRow() == null && m.Selected == null, "lines: the page opens no phone by itself");
            m.Selected = first.Id;
            T.Eq("BAD-0", m.SelectedRow().Name, "lines: the phone the person opened is shown");
            m.Search = "GONE";
            T.Check(m.SelectedRow() == null && m.Selected == first.Id, "lines: a search that hides it shows no other phone, and keeps the choice");
            m.Search = "";
            T.Eq("BAD-0", m.SelectedRow().Name, "lines: it is back when the search is cleared");
        }

        static void ListAge()
        {
            MobileViewModel m = V314MobData.Model(Now, Dev("A", "compliant", 0.1));
            T.Eq("Read 14:00", m.ReadLine(Now.AddMinutes(5)), "list age: a list read within its five minutes says only when");
            T.Eq("Read 14:00, 12 min ago", m.ReadLine(Now.AddMinutes(12)), "list age: an older list says how old it is");
            T.Eq("", new MobileViewModel(null).ReadLine(Now), "list age: nothing before the first read");
        }

        static void Demo()
        {
            MobileDemo d = MobileDemo.Get(Now);
            T.Eq(150, d.Devices.Count, "demo: 150 phones");
            List<MobileDevice> silent = d.Devices.FindAll(delegate (MobileDevice x) { return MobileAge.Days(x.LastSyncUtc, Now) > 200; });
            T.Eq(7, silent.Count, "demo: seven phones silent for most of a year");
            T.Check(silent.TrueForAll(delegate (MobileDevice x) { return x.Compliance == "noncompliant" && x.Name.StartsWith("CON-", StringComparison.Ordinal) && x.Upn.EndsWith("@contoso.com", StringComparison.Ordinal); }), "demo: all listed as not compliant, all Contoso");
            T.Check(silent.Exists(delegate (MobileDevice x) { return MobileAge.Days(x.LastSyncUtc, Now) == 300 || MobileAge.Days(x.LastSyncUtc, Now) == 301; }), "demo: one of them silent for about 300 days");
            // List only, as the page shows it before a phone is opened.
            MobileCounts c = MobileGroups.Count(d.Devices, null, Now);
            T.Check(c.Attention == 2 && c.Quiet == 10, "demo: on the list alone 2 need attention and 10 have not checked in: " + c.Attention + ", " + c.Quiet);
            MobileViewModel m = new MobileViewModel(null);
            m.SetList(d.Source().ReadList(), Now);
            MobileLine head = m.Entries().Find(delegate (MobileLine e) { return e.IsHeader && e.Group == MobileGroup.Quiet; });
            T.Eq("last check-in 9 to 337 days ago, 7 not compliant in Intune", head.Line, "demo: the line of Not checked in");
            // Opening a silent phone does not move it.
            MobileDevice gone = silent[0];
            m.SetDetail(gone.Id, d.Details[gone.Id]);
            T.Eq(MobileGroup.Quiet, m.RowOf(gone.Id).Group, "demo: an opened silent phone stays in Not checked in");
        }

        static void DemoParts()
        {
            MobileDemo demo = MobileDemo.Get(Now);
            MobileDevice d = demo.Devices.Find(delegate (MobileDevice x) { return x.Name == "CON-IPH-0142"; });
            MobileDetail full = demo.Details[d.Id];
            MobileViewModel m = new MobileViewModel(null);
            m.Local = delegate (DateTime utc) { return utc; };
            m.SetList(demo.Source().ReadList(), Now);

            MobileDetail w = MobileDemo.PartState(full, "partwait", Now);
            T.Check(full.Apps.Count == 8 && full.Parts.Apps.State == MobilePartState.Read, "demo parts: the whole read is not changed");
            m.SetDetail(d.Id, w);
            MobileDetailView v = m.Detail(d.Id);
            MobileSection apps = V314MobData.Section(v, "apps"), prof = V314MobData.Section(v, "profiles"), comp = V314MobData.Section(v, "compliance");
            T.Eq("Microsoft Graph asked to wait. Reads again at 14:03.", apps.Status, "demo parts: the apps wait");
            T.Check(apps.StatusWaits && apps.Summary == "waiting" && apps.Items.Count == 0, "demo parts: and show nothing as theirs");
            T.Check(prof.Items.Count == 9 && prof.Status == "Settings catalog profiles: reading\u2026" && !prof.StatusWaits, "demo parts: the profiles show, the Settings catalog profiles are still read");
            T.Check(comp.Items.Count == 2 && comp.Status == "", "demo parts: compliance is read");
            T.Check(v.Problems.Count == 0 && v.Note == null, "demo parts: nothing is said twice under the lists");
            T.Check(v.DiagText.Contains("412 ms, in a batch of 3") && v.DiagText.Contains("HTTP 429"), "demo parts: Copy diagnostics has the call that waits");
            T.Eq(MobileGroup.Healthy, m.RowOf(d.Id).Group, "demo parts: while its apps were never read the phone is judged on the list (compliant)");

            m.SetDetail(d.Id, MobileDemo.PartState(full, "partretried", Now));
            T.Eq("Microsoft Graph asked to wait until 14:03. Refresh this reads it after that.", V314MobData.Section(m.Detail(d.Id), "apps").Status, "demo parts: told to wait a second time, the person reads again");

            m.SetDetail(d.Id, MobileDemo.PartState(full, "partreading", Now));
            v = m.Detail(d.Id);
            T.Check(V314MobData.Section(v, "apps").Reading && V314MobData.Section(v, "profiles").Reading && !V314MobData.Section(v, "compliance").Reading, "demo parts: compliance first, the rest is being read");
            T.Check(!v.Facts.Exists(delegate (KeyValuePair<string, string> f) { return f.Key == "Details"; }), "demo parts: no read time for the details while they are read the first time");

            m.SetDetail(d.Id, full);
            v = m.Detail(d.Id);
            T.Check(v.Sections.TrueForAll(delegate (MobileSection s) { return s.Status == "" && !s.Reading; }) && V314MobData.Section(v, "apps").Items.Count == 8, "demo parts: a phone read in one go has nothing to say about its parts");
            T.Eq(MobileGroup.Attention, m.RowOf(d.Id).Group, "demo parts: and is judged on its failed app");
        }

        static void CopyTexts()
        {
            MobileDemo demo = MobileDemo.Get(Now);
            MobileDevice d = demo.Devices.Find(delegate (MobileDevice x) { return x.Name == "CON-IPH-0142"; });
            MobileViewModel m = new MobileViewModel(null);
            m.Local = delegate (DateTime utc) { return utc; };
            m.SetList(demo.Source().ReadList(), Now);
            m.SetDetail(d.Id, MobileDemo.PartState(demo.Details[d.Id], "partwait", Now));
            string copy = m.CopyDetails(d.Id);
            T.Check(copy.Contains("Apps (required): waiting\r\n  Microsoft Graph asked to wait. Reads again at 14:03."), "copy: Copy details says which part waits: " + copy);
            T.Check(copy.Contains("  Settings catalog profiles: reading\u2026") && copy.Contains("Contoso iOS Wi-Fi: OK"), "copy: and what is read");
            string diag = m.CopyDiagnostics(d.Id);
            string[] lines = diag.Split(new string[] { "\r\n" }, StringSplitOptions.None);
            T.Eq("TrackVice Mobile diagnostics", lines[0], "copy diagnostics: the title");
            T.Check(lines[1].StartsWith("Part | request | answer | time and how it was sent", StringComparison.Ordinal), "copy diagnostics: what the columns are");
            T.Eq("Compliance | GET /deviceManagement/managedDevices/{id}/deviceCompliancePolicyStates | HTTP 200 | 412 ms, in a batch of 3 | 13:59:56", lines[2], "copy diagnostics: a part that was read, with its time and its batch");
            T.Check(lines[4].StartsWith("Apps | GET /users/{id}/mobileAppIntentAndStates/{id} | HTTP 429 | TooManyRequests | asked to wait until 14:03 UTC | 412 ms, in a batch of 3", StringComparison.Ordinal), "copy diagnostics: the part that waits: " + lines[4]);
            T.Check(!diag.Contains("c0ffee") && !diag.Contains("CON-IPH") && !diag.Contains("contoso.com"), "copy diagnostics: no id, phone or user");
            // A line from a source that does not measure keeps its old form.
            List<MobileDiagLine> old = new List<MobileDiagLine>();
            old.Add(MobileDiag.Make("Apps", "GET", "/users/42/mobileAppIntentAndStates", 200, null, null, null, ""));
            T.Check(MobileDiag.Copy(old).EndsWith("Apps | GET /users/{id}/mobileAppIntentAndStates | HTTP 200", StringComparison.Ordinal), "copy diagnostics: a line without a time says none");
            T.Eq("not sent", MobileDiag.Sent(Sent(true, 0, -1)), "copy diagnostics: a call that was held back");
            T.Eq("1840 ms, alone", MobileDiag.Sent(Sent(false, 0, 1840)), "copy diagnostics: a call alone");
        }

        static MobileDiagLine Sent(bool notSent, int batch, long ms)
        {
            MobileDiagLine l = new MobileDiagLine();
            l.NotSent = notSent; l.Batch = batch; l.Ms = ms;
            return l;
        }

        // With the real sign-in: a wait inside the batch does not stop the other readers of the sign-in, a wait of a call
        // that went alone does (the rule for every read), and no request is waited for or sent twice inside the read.
        static void GateOfTheSignIn()
        {
            DateTime now = Now;
            List<TimeSpan> slept = new List<TimeSpan>();
            List<string> posted = new List<string>();
            int reportStatus = 429;
            GraphClient client = GraphClient.ForTest(
                delegate (string url, string token, out int status, out string retry) { status = 200; retry = null; return SetupJson.Obj("value", new List<object>()); },
                delegate (string url, string token, string body, out int status, out string retry)
                {
                    posted.Add(url);
                    status = 200;
                    retry = null;
                    if (url.EndsWith("$batch", StringComparison.Ordinal))
                        return (Dictionary<string, object>)ImeJson.Parse("{\"responses\":[{\"id\":\"compliance\",\"status\":200,\"body\":{\"value\":[]}},{\"id\":\"profiles\",\"status\":200,\"body\":{\"value\":[]}},{\"id\":\"apps\",\"status\":429,\"headers\":{\"Retry-After\":\"7\"},\"body\":{\"error\":{\"code\":\"TooManyRequests\"}}}]}");
                    status = reportStatus;
                    retry = reportStatus == 429 ? "5" : null;
                    return reportStatus == 429 ? new Dictionary<string, object>() : V314MobData.Table(0);
                });
            client.Gate.Clock = delegate { return now; };
            client.Gate.Sleep = delegate (TimeSpan t) { slept.Add(t); now = now + t; };
            GraphMobileSource src = new GraphMobileSource(client);
            src.Clock = delegate { return now; };
            MobileDetail d = new MobileDetail();
            d.Device = V314MobData.Phone("a01", "CON-IPH-0142");
            MobileSteps.Begin(d, true, now);
            src.Step(d);
            T.Check(d.Parts.Apps.State == MobilePartState.Waiting && d.Parts.Compliance.State == MobilePartState.Read, "gate: the batch gave two answers and one wait");
            T.Eq(now.AddSeconds(7), d.Parts.Apps.WaitUntilUtc.Value, "gate: the wait is the Retry-After of that call");
            T.Check(!client.Gate.Remaining().HasValue, "gate: a wait inside the batch does not stop the other readers of the sign-in");
            src.Step(d);
            T.Eq(1, posted.FindAll(delegate (string u) { return u.EndsWith(GraphMobileSource.ConfigReport, StringComparison.Ordinal); }).Count, "gate: the report told to wait five seconds is not sent again inside the read");
            T.Check(slept.TrueForAll(delegate (TimeSpan t) { return t < TimeSpan.FromSeconds(1); }), "gate: and the read does not sleep for it");
            T.Check(d.Parts.Catalog.State == MobilePartState.Waiting && d.Parts.Catalog.WaitUntilUtc.Value == now.AddSeconds(5), "gate: the report waits exactly as long as Graph said");
            T.Check(client.Gate.Remaining().HasValue, "gate: a wait of a call that went alone holds the sign-in, as for every other read");
            // The read after the wait: both parts, once.
            reportStatus = 200;
            now = now.AddSeconds(8);
            T.Check(MobileSteps.Again(d), "gate: both parts may be read once more");
            int before = posted.Count;
            while (src.Step(d)) { }
            T.Check(posted.Count - before == 2 && d.Parts.Catalog.State == MobilePartState.Read, "gate: after the wait one batch for the apps and the report once");
            T.Check(!MobileSteps.Again(d), "gate: there is no second automatic read");
        }
    }
}
