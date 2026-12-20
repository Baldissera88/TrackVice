namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    public static class V310VerdictTests
    {
        static readonly DateTime Now = new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc);

        public static void Run()
        {
            Age();
            ListOnly();
            Attention();
            Waiting();
            Quiet();
            Order();
        }

        static MobileDevice Dev(string compliance, double syncHoursAgo, double enrolledDaysAgo)
        {
            MobileDevice d = new MobileDevice();
            d.Id = "d1"; d.Name = "CON-IPH-0001"; d.Platform = MobilePlatform.IOS; d.Compliance = compliance;
            d.LastSyncUtc = Now.AddHours(-syncHoursAgo);
            d.EnrolledUtc = Now.AddDays(-enrolledDaysAgo);
            return d;
        }

        static MobileDetail Det(MobileDevice d)
        {
            MobileDetail x = new MobileDetail();
            x.Device = d;
            return x;
        }

        static MobileApp App(string name, MobileState s)
        {
            MobileApp a = new MobileApp();
            a.Name = name; a.State = s; a.Intent = MobileIntent.Required;
            return a;
        }

        static MobilePolicy Pol(string name, MobilePolicyState s)
        {
            MobilePolicy p = new MobilePolicy();
            p.Name = name; p.State = s;
            return p;
        }

        static void Age()
        {
            T.Eq("just now", MobileAge.Text(Now.AddSeconds(-20), Now), "age: seconds are just now");
            T.Eq("12 min ago", MobileAge.Text(Now.AddMinutes(-12), Now), "age: minutes");
            T.Eq("2 h ago", MobileAge.Text(Now.AddHours(-2).AddMinutes(-10), Now), "age: hours");
            T.Eq("9 days ago", MobileAge.Text(Now.AddDays(-9), Now), "age: days");
            T.Eq("1 day ago", MobileAge.Text(Now.AddHours(-30), Now), "age: one day");
            T.Eq(MobileAge.NotKnown, MobileAge.Text(null, Now), "age: a missing time is safe");
            T.Eq(MobileAge.NotKnown, MobileAge.Text(Now.AddHours(3), Now), "age: a time in the future is safe");
            T.Eq("just now", MobileAge.Text(Now.AddMinutes(2), Now), "age: a little clock drift is just now");
            T.Eq(MobileAge.NotKnown, MobileAge.Text(DateTime.MinValue, Now), "age: the zero time is safe");
        }

        static void ListOnly()
        {
            MobileVerdict v = MobileJudge.Judge(Dev("compliant", 2, 90), null, Now);
            T.Check(v.Group == MobileGroup.Healthy && !v.HasDetail, "verdict: list data only is healthy with HasDetail false");
            T.Check(v.Reason.IndexOf("not looked at", StringComparison.Ordinal) >= 0, "verdict: the reason says apps and profiles were not looked at");
            v = MobileJudge.Judge(Dev("noncompliant", 2, 90), null, Now);
            T.Check(v.Group == MobileGroup.Attention && v.Reason == "Not compliant.", "verdict: list data can judge compliance");
            T.Check(MobileJudge.Judge(Dev("compliant", 2, 90), Det(Dev("compliant", 2, 90)), Now).HasDetail, "verdict: with detail HasDetail is true");
        }

        static void Attention()
        {
            MobileDevice d = Dev("compliant", 2, 90);
            MobileDetail x = Det(d);
            MobileApp a = App("Outlook", MobileState.Failed);
            a.Code = 0x87D11388u;
            x.Apps.Add(a);
            x.Apps.Add(App("Teams", MobileState.Pending));
            MobileVerdict v = MobileJudge.Judge(d, x, Now);
            T.Check(v.Group == MobileGroup.Attention, "verdict: a failed required app is attention");
            T.Check(v.Reason.StartsWith("Outlook failed. The device was busy", StringComparison.Ordinal), "verdict: the reason names the app and the plain cause");
            T.Eq("Outlook", v.Worst, "verdict: worst is the failed app");

            x = Det(d);
            a = App("Teams", MobileState.Failed);
            a.Code = 0x87D13B64u;
            x.Apps.Add(a);
            T.Eq("Teams failed. Intune code 0x87D13B64, see Intune.", MobileJudge.Judge(d, x, Now).Reason, "verdict: an unconfirmed code is shown raw");

            x = Det(d);
            a = App("Games", MobileState.Failed);
            a.Intent = MobileIntent.Available;
            x.Apps.Add(a);
            T.Check(MobileJudge.Judge(d, x, Now).Group == MobileGroup.Healthy, "verdict: a failed available app is not attention");

            x = Det(d);
            MobilePolicy p = Pol("Contoso iOS restrictions", MobilePolicyState.Error);
            MobileSetting s = new MobileSetting();
            s.Name = "Block App Store"; s.State = MobilePolicyState.Error; s.Text = "Needs a supervised device";
            p.Settings.Add(s);
            x.Profiles.Add(p);
            v = MobileJudge.Judge(d, x, Now);
            T.Eq("Contoso iOS restrictions has an error. Setting: Block App Store. Needs a supervised device.", v.Reason, "verdict: a profile error names the setting");
            p.State = MobilePolicyState.Conflict;
            T.Check(MobileJudge.Judge(d, x, Now).Reason.Contains("has a conflict."), "verdict: a profile conflict says conflict");

            x = Det(d);
            p = Pol("Contoso compliance", MobilePolicyState.NotCompliant);
            s = new MobileSetting();
            s.Name = "Minimum OS version"; s.State = MobilePolicyState.NotCompliant;
            p.Settings.Add(s);
            x.Compliance.Add(p);
            v = MobileJudge.Judge(Dev("noncompliant", 2, 90), x, Now);
            T.Eq("Not compliant: Minimum OS version.", v.Reason, "verdict: not compliant names the failing setting");
            T.Eq("Minimum OS version", v.Worst, "verdict: worst is the setting");

            x = Det(d);
            x.Apps.Add(App("A", MobileState.Failed));
            x.Apps.Add(App("B", MobileState.Failed));
            x.Apps.Add(App("C", MobileState.Failed));
            T.Check(MobileJudge.Judge(d, x, Now).Reason.EndsWith("2 more problems.", StringComparison.Ordinal), "verdict: more problems are counted");
            x.Apps.RemoveAt(2);
            T.Check(MobileJudge.Judge(d, x, Now).Reason.EndsWith("1 more problem.", StringComparison.Ordinal), "verdict: one more problem");
            // The name from Graph is cleaned.
            x = Det(d);
            x.Apps.Add(App("Bad\u0001Name", MobileState.Failed));
            T.Check(MobileJudge.Judge(d, x, Now).Worst.IndexOf('\u0001') < 0, "verdict: names are cleaned");
        }

        static void Waiting()
        {
            MobileDevice d = Dev("compliant", 1, 90);
            MobileDetail x = Det(d);
            x.Apps.Add(App("Outlook", MobileState.Pending));
            x.Apps.Add(App("Teams", MobileState.Pending));
            MobileVerdict v = MobileJudge.Judge(d, x, Now);
            T.Check(v.Group == MobileGroup.Waiting && v.Reason == "2 apps pending.", "verdict: pending apps wait");
            x = Det(d);
            x.Profiles.Add(Pol("Wi-Fi", MobilePolicyState.Pending));
            T.Eq("1 profile pending.", MobileJudge.Judge(d, x, Now).Reason, "verdict: a pending profile waits");
            v = MobileJudge.Judge(Dev("inGracePeriod", 1, 90), null, Now);
            T.Check(v.Group == MobileGroup.Waiting && v.Reason.Contains("grace"), "verdict: the grace period waits");
            v = MobileJudge.Judge(Dev("unknown", 0.5, 0.03), null, Now);
            T.Check(v.Group == MobileGroup.Waiting && v.Reason.Contains("Enrolled 43 min ago"), "verdict: enrolled less than 24 h ago waits");
            T.Check(MobileJudge.Judge(Dev("compliant", 1, 1.5), null, Now).Group == MobileGroup.Healthy, "verdict: enrolled 36 h ago does not wait");
            // A phone enrolled an hour ago that has not checked in yet is waiting, not silent.
            MobileDevice n = Dev("unknown", 0, 0.04);
            n.LastSyncUtc = null;
            T.Check(MobileJudge.Judge(n, null, Now).Group == MobileGroup.Waiting, "verdict: new and no check-in yet waits");
        }

        static void Quiet()
        {
            MobileVerdict v = MobileJudge.Judge(Dev("compliant", 24 * 9, 400), null, Now);
            T.Check(v.Group == MobileGroup.Quiet && v.Reason == "Not checked in for 9 days.", "verdict: 9 days without check-in is quiet");
            T.Check(MobileJudge.Judge(Dev("compliant", 24 * 6.5, 400), null, Now).Group == MobileGroup.Healthy, "verdict: 6 days is still healthy");
            T.Check(MobileJudge.Judge(Dev("compliant", 24 * 7, 400), null, Now).Group == MobileGroup.Quiet, "verdict: 7 days is quiet");
            MobileDevice d = Dev("compliant", 1, 400);
            d.LastSyncUtc = null;
            v = MobileJudge.Judge(d, null, Now);
            T.Check(v.Group == MobileGroup.Quiet && v.Reason.Contains("no check-in time"), "verdict: no check-in time at all is quiet and says so");
            d.LastSyncUtc = Now.AddDays(3);
            T.Check(MobileJudge.Judge(d, null, Now).Group == MobileGroup.Healthy, "verdict: a check-in in the future is not quiet");
            T.Check(MobileJudge.Judge(Dev("noncompliant", 24 * 9, 400), null, Now).Group == MobileGroup.Attention, "verdict: not compliant beats not checked in");
            T.Check(MobileJudge.Judge(null, null, Now).Group == MobileGroup.Quiet, "verdict: no device is safe");
        }

        static void Order()
        {
            MobileDevice d = Dev("compliant", 2, 90);
            MobileDetail x = Det(d);
            MobileApp a = App("Late", MobileState.Failed);
            a.LastUtc = Now.AddDays(-1);
            x.Apps.Add(a);
            a = App("Early", MobileState.Failed);
            a.LastUtc = Now.AddDays(-5);
            x.Apps.Add(a);
            T.Check(MobileJudge.Judge(d, x, Now).SinceUtc == Now.AddDays(-5), "verdict: since is the oldest problem");
        }
    }
}
