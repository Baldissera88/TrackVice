namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.1.1: why a phone is in Needs attention, counted under the group name, and the quiet line that says what the numbers count.
    public static class V311AttentionTests
    {
        static readonly DateTime Now = V310ViewData.Now;

        public static void Run()
        {
            Causes();
            Header();
            Explain();
            WaitNote();
        }

        static MobileDevice P(string id, string compliance, double syncHoursAgo)
        {
            return V310ViewData.Phone(id, "CON-" + id, MobilePlatform.Android, "Pixel 8", "Anna Hansen", compliance, syncHoursAgo, 90);
        }

        static void Causes()
        {
            MobileVerdict v = MobileJudge.Judge(P("1", "noncompliant", 2), null, Now);
            T.Check(v.Group == MobileGroup.Attention && v.Cause == MobileCause.NotCompliant, "cause: not compliant from the list alone");
            v = MobileJudge.Judge(P("1", "conflict", 2), null, Now);
            T.Eq(MobileCause.ComplianceConflict, v.Cause, "cause: conflict");
            v = MobileJudge.Judge(P("1", "error", 2), null, Now);
            T.Eq(MobileCause.ComplianceError, v.Cause, "cause: error");
            // These are not Needs attention from the list alone.
            foreach (string c in new string[] { "unknown", "compliant", "ingraceperiod", "configmanager", "", "notevaluated" })
                T.Check(MobileJudge.Judge(P("1", c, 2), null, Now).Group != MobileGroup.Attention, "cause: compliance '" + c + "' alone is not Needs attention");
            MobileDetail det = new MobileDetail();
            det.Apps.Add(V310ViewData.App("Contoso Outlook", MobileState.Failed, 0x87D11388u));
            v = MobileJudge.Judge(P("1", "compliant", 2), det, Now);
            T.Check(v.Group == MobileGroup.Attention && v.Cause == MobileCause.AppFailed, "cause: a failed required app");
            det = new MobileDetail();
            det.Profiles.Add(V310ViewData.Policy("Contoso VPN", MobilePolicyKind.Profile, MobilePolicyState.Conflict, null));
            T.Eq(MobileCause.ProfileProblem, MobileJudge.Judge(P("1", "compliant", 2), det, Now).Cause, "cause: a profile in conflict");
            v = MobileJudge.Judge(P("1", "ingraceperiod", 2), null, Now);
            T.Check(v.Group == MobileGroup.Waiting && v.Cause == MobileCause.GracePeriod, "cause: grace period waits");
            T.Eq("", MobileJudge.Judge(P("1", "compliant", 2), null, Now).Cause, "cause: a healthy phone has none");
            T.Check(MobileCause.FromList(MobileCause.NotCompliant) && !MobileCause.FromList(MobileCause.AppFailed), "cause: which causes come from the list alone");
        }

        static MobileViewModel Model(int notCompliant, int appFailed, int healthy)
        {
            MobileViewModel m = new MobileViewModel(new MobileVerdicts());
            m.NowUtc = Now;
            MobileList l = new MobileList();
            for (int i = 0; i < notCompliant; i++) l.Devices.Add(P("n" + i, "noncompliant", 2));
            for (int i = 0; i < appFailed; i++) l.Devices.Add(P("a" + i, "compliant", 2));
            for (int i = 0; i < healthy; i++) l.Devices.Add(P("h" + i, "compliant", 2));
            m.SetList(l, Now);
            for (int i = 0; i < appFailed; i++)
            {
                MobileDetail d = new MobileDetail();
                d.Device = l.Devices[notCompliant + i];
                d.ReadUtc = Now;
                d.Apps.Add(V310ViewData.App("Contoso Outlook", MobileState.Failed, 0x87D11388u));
                m.SetDetail("a" + i, d);
            }
            return m;
        }

        static void Header()
        {
            MobileViewModel m = Model(5, 2, 3);
            List<MobileLine> lines = m.Entries();
            MobileLine h = lines[0];
            T.Check(h.IsHeader && h.Group == MobileGroup.Attention && h.Count == 7, "header: seven phones need attention");
            T.Eq("5 not compliant, 2 with a failed app", h.Line, "header: the group says what put the phones there, most first");
            foreach (MobileLine e in lines) if (!e.IsHeader && e.Group == MobileGroup.Attention) T.Check(e.Row.Reason.Length > 0 && e.Row.Cause.Length > 0, "header: every row of the group has its reason");
            T.Eq("3 not opened", lines[lines.Count - 1].Line, "header: Healthy says how many phones were not opened");
            T.Eq("", MobileViewModel.CauseLine(new List<MobileRow>()), "header: an empty group says nothing");
        }

        static void Explain()
        {
            MobileViewModel m = Model(0, 0, 0);
            T.Eq("", m.ExplainLine(), "explain: nothing for no phones");
            m = Model(2, 0, 5);
            string t = m.ExplainLine();
            T.Check(t.StartsWith("Needs attention counts", StringComparison.Ordinal) && t.Contains("not compliant") && t.Contains("failed required app"), "explain: says what Needs attention counts");
            T.Check(t.Contains("Waiting counts"), "explain: and Waiting");
            T.Check(!t.Contains("Mark devices with no compliance policy"), "explain: no hint for a few phones");
            m = Model(30, 2, 10);
            T.Check(m.ExplainLine().Contains("Mark devices with no compliance policy assigned as"), "explain: many not-compliant phones from the list get the hint where it often comes from");
            m = Model(4, 20, 10);
            T.Check(!m.ExplainLine().Contains("Mark devices"), "explain: no hint when most come from failed apps");
        }

        // 3.1.4: there is no note for the whole phone any more. Each part says how it stands, in its own section.
        static void WaitNote()
        {
            MobileViewModel m = Model(1, 0, 1);
            MobileDetailView v = m.Detail("n0");
            T.Check(v.Loading && v.Sections.Count == 3 && v.Sections[0].Status == MobileViewModel.ReadingText, "wait note: before the first read every part says it is being read");
            MobileDetail d = new MobileDetail();
            d.Device = m.RowOf("n0").Device;
            d.ReadUtc = Now;
            MobileSteps.Begin(d, true, Now);
            foreach (MobilePart p in d.Parts.All) { p.State = MobilePartState.Read; p.ReadUtc = Now; }
            d.Parts.Apps.State = MobilePartState.Waiting;
            d.Parts.Apps.ReadUtc = DateTime.MinValue;
            d.Parts.Apps.WaitUntilUtc = Now.AddSeconds(30);
            m.SetDetail("n0", d);
            v = m.Detail("n0");
            T.Check(!v.Loading && v.Sections[0].Status.StartsWith("Microsoft Graph asked to wait. Reads again at ", StringComparison.Ordinal) && v.Sections[0].StatusWaits, "wait note: the part that waits says so and when it reads again");
            T.Check(v.Sections[2].Status == "" && string.IsNullOrEmpty(v.Note), "wait note: the parts that were read say nothing, and there is no note for the whole phone");
        }
    }
}
