namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    // How long ago a time was, in words. Safe for a missing time and for a time in the future (a clock that is off).
    public static class MobileAge
    {
        public const string NotKnown = "time not known";

        public static string Text(DateTime? utc, DateTime nowUtc)
        {
            if (!utc.HasValue || utc.Value.Year < 2000 || utc.Value.Year >= 9000) return NotKnown;
            TimeSpan d = nowUtc - utc.Value;
            // A few minutes ahead is clock drift; further ahead is wrong.
            if (d.TotalMinutes < -5) return NotKnown;
            if (d.TotalSeconds < 60) return "just now";
            if (d.TotalMinutes < 60) return ((int)d.TotalMinutes).ToString(CultureInfo.InvariantCulture) + " min ago";
            if (d.TotalHours < 24) return ((int)d.TotalHours).ToString(CultureInfo.InvariantCulture) + " h ago";
            int days = (int)d.TotalDays;
            return days.ToString(CultureInfo.InvariantCulture) + (days == 1 ? " day ago" : " days ago");
        }

        // Whole days since the time, or -1 when it is missing or in the future.
        public static int Days(DateTime? utc, DateTime nowUtc)
        {
            if (!utc.HasValue || utc.Value.Year < 2000 || utc.Value.Year >= 9000) return -1;
            TimeSpan d = nowUtc - utc.Value;
            if (d.TotalMinutes < -5) return -1;
            return d.TotalDays < 0 ? 0 : (int)d.TotalDays;
        }
    }

    // How an app that Intune put on the phone, or took off it, stands. The verdict and the details both use it, so they never say
    // different things about one app.
    public enum MobileAppStand { NotCounted, Failed, Pending, NotInstalled, NoStatus, Installed, Removed, NotApplicable }

    public static class MobileAppStands
    {
        public static MobileAppStand Of(MobileApp a)
        {
            if (a.Intent == MobileIntent.Available) return MobileAppStand.NotCounted;
            bool remove = a.Intent == MobileIntent.Removal;
            switch (a.State)
            {
                case MobileState.Failed: return MobileAppStand.Failed;
                case MobileState.Pending: return MobileAppStand.Pending;
                case MobileState.Installed: return remove ? MobileAppStand.Pending : MobileAppStand.Installed;
                case MobileState.NotInstalled: return remove ? MobileAppStand.Removed : MobileAppStand.NotInstalled;
                case MobileState.NotApplicable: return MobileAppStand.NotApplicable;
                default: return MobileAppStand.NoStatus;
            }
        }
    }

    // The short words for what put a phone in Needs attention or Waiting, to count them under the group's name.
    public static class MobileCause
    {
        public const string NotCompliant = "not compliant", ComplianceConflict = "in compliance conflict", ComplianceError = "with a compliance error",
            AppFailed = "with a failed app", ProfileProblem = "with a profile problem", PolicyProblem = "with a compliance policy problem",
            AppPending = "with an app pending", ProfilePending = "with a profile pending", AppNoStatus = "with an app without a status", GracePeriod = "in the grace period",
            RemovalPending = "with a wipe or retire pending", JustEnrolled = "just enrolled";

        // True for the causes that come from the compliance state Intune gives in the list, before any app or profile is read.
        public static bool FromList(string cause)
        {
            return cause == NotCompliant || cause == ComplianceConflict || cause == ComplianceError;
        }
    }

    // Which group a phone is in, and why, in one line.
    public static class MobileJudge
    {
        public const int QuietDays = 7;
        public const int NewHours = 24;
        // A phone that has not checked in for more than this many days is in Not checked in, whatever Intune lists for it: a
        // phone that is switched off cannot become compliant, and nobody can fix it from here. (Intune itself marks a phone
        // not compliant when it has not checked in for the validity period, 30 days unless changed.) The one place to change it.
        public const int SilentDays = 30;

        const int Name = 80;

        // detail is optional. Without it only compliance, check-in and enrolment age are judged and HasDetail is false.
        public static MobileVerdict Judge(MobileDevice d, MobileDetail detail, DateTime nowUtc)
        {
            return Judge(d, detail, nowUtc, QuietDays);
        }

        public static MobileVerdict Judge(MobileDevice d, MobileDetail detail, DateTime nowUtc, int quietDays)
        {
            MobileVerdict v = new MobileVerdict();
            v.Worst = "";
            v.Reason = "";
            if (d == null)
            {
                v.Group = MobileGroup.Quiet;
                v.Reason = "No device.";
                return v;
            }
            bool full = detail != null;
            v.HasDetail = full;
            DateTime? last = Txt.Sane(d.LastSyncUtc);
            DateTime? enrolled = Txt.Sane(d.EnrolledUtc);
            string comp = (d.Compliance ?? "").Trim().ToLowerInvariant();
            MobilePlatform plat = d.Platform;

            // 0. Silent for more than SilentDays: Not checked in, with what Intune lists said quietly after the age.
            int silent = MobileAge.Days(last, nowUtc);
            if (last.HasValue && silent > SilentDays)
            {
                v.Group = MobileGroup.Quiet;
                v.SilentNotCompliant = comp == "noncompliant" || comp == "conflict" || comp == "error";
                v.Reason = "Not checked in for " + silent.ToString(CultureInfo.InvariantCulture) + " days."
                    + (comp == "noncompliant" ? " Intune lists it as not compliant." : comp == "conflict" ? " Intune lists a compliance conflict." : comp == "error" ? " Intune lists a compliance error." : "");
                v.SinceUtc = last;
                return v;
            }

            // 0b. No check-in time at all, and enrolled longer ago than SilentDays (or nobody knows when): the same. A phone
            // Intune never heard of cannot become compliant either. One that was enrolled lately is judged as before.
            bool newDevice = enrolled.HasValue && MobileAge.Days(enrolled, nowUtc) >= 0 && (nowUtc - enrolled.Value).TotalHours < NewHours;
            int enrolledDays = MobileAge.Days(enrolled, nowUtc);
            if (!last.HasValue && !newDevice && (enrolledDays < 0 || enrolledDays > SilentDays))
            {
                v.Group = MobileGroup.Quiet;
                v.SilentNotCompliant = comp == "noncompliant" || comp == "conflict" || comp == "error";
                v.Reason = "Not checked in. Intune has no check-in time for this device."
                    + (comp == "noncompliant" ? " Intune lists it as not compliant." : comp == "conflict" ? " Intune lists a compliance conflict." : comp == "error" ? " Intune lists a compliance error." : "");
                v.SinceUtc = enrolled;
                return v;
            }

            // 1. Needs attention: something failed or is not compliant.
            List<string> bad = new List<string>();
            string first = null, firstWorst = "", cause = "";
            DateTime? since = null;
            if (full)
            {
                foreach (MobileApp a in detail.Apps)
                {
                    if (MobileAppStands.Of(a) != MobileAppStand.Failed) continue;
                    string name = Nice(a.Name, "An app");
                    MobileErrorText e = MobileErrors.ForApp(a, plat);
                    if (bad.Count == 0) cause = MobileCause.AppFailed;
                    Note(bad, ref first, ref firstWorst, ref since, name + (a.Intent == MobileIntent.Removal ? " could not be removed. " : " failed. ") + e.Line, name, a.LastUtc);
                }
                foreach (MobilePolicy p in detail.Profiles)
                {
                    if (p.State != MobilePolicyState.Error && p.State != MobilePolicyState.Conflict) continue;
                    string name = Nice(p.Name, "A profile");
                    if (bad.Count == 0) cause = MobileCause.ProfileProblem;
                    string text = name + (p.State == MobilePolicyState.Conflict ? " has a conflict." : " has an error.");
                    MobileSetting s = FirstBad(p);
                    if (s != null && !string.IsNullOrEmpty(s.Name)) text += " Setting: " + Txt.Clean(s.Name, Name, false) + ".";
                    if (s != null) text += SettingWhy(s, plat);
                    Note(bad, ref first, ref firstWorst, ref since, text, name, p.LastUtc);
                }
                foreach (MobilePolicy p in detail.Compliance)
                {
                    if (p.State != MobilePolicyState.NotCompliant && p.State != MobilePolicyState.Error && p.State != MobilePolicyState.Conflict) continue;
                    string name = Nice(p.Name, "A compliance policy");
                    if (bad.Count == 0) cause = MobileCause.PolicyProblem;
                    MobileSetting s = FirstBad(p);
                    string text = p.State == MobilePolicyState.NotCompliant ? "Not compliant" : (p.State == MobilePolicyState.Conflict ? "Compliance conflict" : "Compliance error");
                    text += s != null && !string.IsNullOrEmpty(s.Name) ? ": " + Txt.Clean(s.Name, Name, false) + "." : " (" + name + ").";
                    Note(bad, ref first, ref firstWorst, ref since, text, s != null && !string.IsNullOrEmpty(s.Name) ? Txt.Clean(s.Name, Name, false) : name, p.LastUtc);
                }
            }
            if (bad.Count == 0 && (comp == "noncompliant" || comp == "conflict" || comp == "error"))
            {
                cause = comp == "noncompliant" ? MobileCause.NotCompliant : (comp == "conflict" ? MobileCause.ComplianceConflict : MobileCause.ComplianceError);
                string text = comp == "noncompliant" ? "Not compliant." : (comp == "conflict" ? "Compliance conflict." : "Compliance error.");
                Note(bad, ref first, ref firstWorst, ref since, text, "Compliance", last);
            }
            if (bad.Count > 0)
            {
                v.Group = MobileGroup.Attention;
                v.Cause = cause;
                v.Reason = first + (bad.Count > 1 ? " " + (bad.Count - 1) + (bad.Count == 2 ? " more problem." : " more problems.") : "");
                v.Worst = firstWorst;
                v.SinceUtc = since ?? last;
                return v;
            }

            // 2. Not checked in for a week or more.
            int quiet = MobileAge.Days(last, nowUtc);
            if (!last.HasValue)
            {
                if (!newDevice)
                {
                    v.Group = MobileGroup.Quiet;
                    v.Reason = "Not checked in. Intune has no check-in time for this device.";
                    v.SinceUtc = enrolled;
                    return v;
                }
            }
            else if (quiet >= quietDays)
            {
                v.Group = MobileGroup.Quiet;
                v.Reason = "Not checked in for " + quiet.ToString(CultureInfo.InvariantCulture) + " days.";
                v.SinceUtc = last;
                return v;
            }

            // 3. Waiting: pending work, grace period, or just enrolled.
            List<string> wait = new List<string>();
            string waitWorst = "";
            DateTime? waitSince = null;
            int apps = 0, noStatus = 0, profiles = 0;
            if (full)
            {
                foreach (MobileApp a in detail.Apps)
                {
                    MobileAppStand s = MobileAppStands.Of(a);
                    if (s == MobileAppStand.NoStatus) noStatus++;
                    else if (s == MobileAppStand.Pending || s == MobileAppStand.NotInstalled) apps++;
                    else continue;
                    if (waitWorst.Length == 0) waitWorst = Nice(a.Name, "An app");
                    Older(ref waitSince, a.LastUtc);
                }
                foreach (MobilePolicy p in detail.Profiles)
                {
                    if (p.State != MobilePolicyState.Pending) continue;
                    profiles++;
                    if (waitWorst.Length == 0) waitWorst = Nice(p.Name, "A profile");
                    Older(ref waitSince, p.LastUtc);
                }
            }
            if (apps > 0) wait.Add(apps + (apps == 1 ? " app pending." : " apps pending."));
            if (noStatus > 0) wait.Add(noStatus + (noStatus == 1 ? " app without a status yet." : " apps without a status yet."));
            if (profiles > 0) wait.Add(profiles + (profiles == 1 ? " profile pending." : " profiles pending."));
            if (comp == "ingraceperiod")
            {
                wait.Add("In the grace period for compliance.");
                if (waitWorst.Length == 0) waitWorst = "Compliance";
                Older(ref waitSince, last);
            }
            string removal = RemovalOf(d.Management);
            if (removal.Length > 0)
            {
                // Said first: it matters more than an app that is on its way.
                wait.Insert(0, removal);
                waitWorst = removal.TrimEnd('.');
                Older(ref waitSince, last);
            }
            if (newDevice)
            {
                wait.Add("Enrolled " + MobileAge.Text(enrolled, nowUtc) + ".");
                if (waitWorst.Length == 0) waitWorst = "Enrolment";
                Older(ref waitSince, enrolled);
            }
            if (wait.Count > 0)
            {
                v.Group = MobileGroup.Waiting;
                v.Cause = removal.Length > 0 ? MobileCause.RemovalPending : apps > 0 ? MobileCause.AppPending : noStatus > 0 ? MobileCause.AppNoStatus : profiles > 0 ? MobileCause.ProfilePending : comp == "ingraceperiod" ? MobileCause.GracePeriod : MobileCause.JustEnrolled;
                v.Reason = string.Join(" ", wait.ToArray());
                v.Worst = waitWorst;
                v.SinceUtc = waitSince ?? last;
                return v;
            }

            // 4. Healthy.
            v.Group = MobileGroup.Healthy;
            // A phone whose apps, profiles or compliance could not all be read is not called fine: only what was read is.
            // Nor is one with a profile or policy state that is not known.
            bool partial = full && (detail.Problems.Count > 0 || detail.Profiles.Exists(NotKnown) || detail.Compliance.Exists(NotKnown));
            v.Partial = partial;
            // Reasons to hold back the green mark, the weightiest first.
            v.Mark = comp != "compliant" && comp != "configmanager" ? MobileMark.NoResult : partial ? MobileMark.Partial : !full ? MobileMark.ListOnly : MobileMark.Fine;
            if (comp == "compliant") v.Reason = full && !partial ? "Everything is fine." : partial ? "Partly read. Nothing wrong in what was read." : "Compliant and checked in.";
            else if (comp == "configmanager") v.Reason = (partial ? "Partly read. " : "") + "Compliance is judged by Configuration Manager.";
            else v.Reason = (partial ? "Partly read. " : "") + "No compliance result yet.";
            if (!full) v.Reason += " Apps and profiles not looked at.";
            v.SinceUtc = last;
            return v;
        }

        static bool NotKnown(MobilePolicy p)
        {
            return p.State == MobilePolicyState.Unknown;
        }

        // "Wipe pending." while Intune is about to wipe, retire or delete the phone, else nothing.
        static string RemovalOf(string management)
        {
            switch (MobileText.Norm(management))
            {
                case "wipepending":
                case "wipeissued": return "Wipe pending.";
                case "retirepending":
                case "retireissued": return "Retire pending.";
                case "deletepending": return "Delete pending.";
                default: return "";
            }
        }

        static string Nice(string s, string fallback)
        {
            string c = Txt.Clean(s, Name, false);
            return string.IsNullOrEmpty(c) ? fallback : c;
        }

        // Why a setting failed, as one more sentence: the text Graph gave, else the table's words for its code. Or nothing.
        static string SettingWhy(MobileSetting s, MobilePlatform plat)
        {
            string t = Txt.Clean(s.Text, 160, false);
            if (!string.IsNullOrEmpty(t))
            {
                t = t.Trim();
                return " " + (t.EndsWith(".", StringComparison.Ordinal) ? t : t + ".");
            }
            if (string.IsNullOrEmpty(s.Code)) return "";
            MobileErrorText e = MobileErrors.ForSetting(s, plat);
            return " " + e.Plain;
        }

        static MobileSetting FirstBad(MobilePolicy p)
        {
            foreach (MobileSetting s in p.Settings)
                if (s.State == MobilePolicyState.Error || s.State == MobilePolicyState.Conflict || s.State == MobilePolicyState.NotCompliant) return s;
            return null;
        }

        static void Older(ref DateTime? slot, DateTime? t)
        {
            t = Txt.Sane(t);
            if (t.HasValue && (!slot.HasValue || t.Value < slot.Value)) slot = t;
        }

        static void Note(List<string> bad, ref string first, ref string firstWorst, ref DateTime? since, string text, string worst, DateTime? t)
        {
            if (bad.Count == 0) { first = text; firstWorst = worst; }
            bad.Add(text);
            Older(ref since, t);
        }
    }
}
