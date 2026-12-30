namespace TrackVice
{
    using System;
    using System.Collections.Generic;

    // Phones and tablets enrolled in Intune: what the Mobile page shows. Separate from Session and Obs, because a phone has
    // no deployment timeline. Everything here is read from Microsoft Graph and kept in memory only.

    public enum MobilePlatform { Android, IOS, IPadOS }

    public enum MobileOwner { Unknown, Company, Personal }

    public enum MobileMode
    {
        Unknown, AeFullyManaged, AeDedicated, AeWorkProfileCorporate, AeWorkProfilePersonal, AndroidDeviceAdmin,
        AppleAde, AppleDeviceEnrollment, AppleUserEnrollment, AndroidAosp
    }

    public enum MobileState { Unknown, Installed, Pending, Failed, NotInstalled, NotApplicable }

    // Removal: Intune was told to take the app off the phone.
    public enum MobileIntent { Required, Available, Removal }

    public enum MobilePolicyKind { Profile, Compliance }

    public enum MobilePolicyState { NotApplicable, Ok, Error, Conflict, NotCompliant, Pending, Unknown }

    // The groups of the page, in the order shown.
    public enum MobileGroup { Attention, Waiting, Quiet, Healthy }

    // The mark of a phone in Healthy (the other groups ignore it). Fine: everything was read and is fine. ListOnly: compliant
    // and checked in, but its apps and profiles were not read. Partial: a part could not be read. NoResult: Intune has no
    // compliance result for it.
    public enum MobileMark { Fine, ListOnly, Partial, NoResult }

    public sealed class MobileDevice
    {
        public string Id, Name, OsVersion, Model, Maker, Serial, UserId, Upn, UserName;
        public MobilePlatform Platform;
        public MobileOwner Owner;
        public DateTime? EnrolledUtc, LastSyncUtc;
        // The compliance state as Intune wrote it.
        public string Compliance;
        // The management state as Intune wrote it ("managed", "wipePending", "retireIssued", ...).
        public string Management;
        public MobileMode Mode;
        // The enrolment profile, when Graph names it.
        public string Profile;
        // Null when Graph does not say.
        public bool? Supervised;
        public DateTime ReadUtc;
    }

    public sealed class MobileApp
    {
        public string AppId, Name, Kind;
        public MobileIntent Intent;
        public MobileState State;
        public uint? Code;
        // InstallStateDetail as Intune wrote it.
        public string Detail;
        public DateTime? LastUtc;
    }

    public sealed class MobileSetting
    {
        public string Name, Code, Text;
        public MobilePolicyState State;
    }

    public sealed class MobilePolicy
    {
        public string Id, Name;
        public MobilePolicyKind Kind;
        public MobilePolicyState State;
        public readonly List<MobileSetting> Settings = new List<MobileSetting>();
        public DateTime? LastUtc;
        // Only in the profiles report: Intune has no list of its settings under deviceConfigurationStates.
        public bool FromReport;
    }

    // How one part of a phone's details stands. Read is the default, so a detail that was filled in one go (the demo, a source
    // without stages) needs to say nothing.
    public enum MobilePartState
    {
        // The answer is in the detail (or the part was never asked and nothing says otherwise).
        Read,
        // Asked for, no answer yet. What an earlier read gave stays shown meanwhile.
        Reading,
        // Microsoft Graph asked to wait: WaitUntilUtc says until when.
        Waiting,
        // Could not be read: Why says it in one line.
        Failed
    }

    // One part of the details of a phone: what is asked for with one request.
    public sealed class MobilePart
    {
        public readonly string Key;
        public MobilePartState State;
        // When the answer that is shown was read. MinValue: never (or the detail has one time for all, MobileDetail.ReadUtc).
        public DateTime ReadUtc;
        public DateTime? WaitUntilUtc;
        // The HTTP status of the answer that asked for the wait.
        public int WaitStatus;
        // The one line for the person when the part is not read, or null.
        public string Why;
        // True once the one automatic read after a wait was used (or will not be made): the next read is the person's.
        public bool Retried;

        public MobilePart(string key)
        {
            Key = key;
        }

        // Something of this part is shown: it was read now or before.
        public bool Has
        {
            get { return State == MobilePartState.Read || ReadUtc != DateTime.MinValue; }
        }

        internal void CopyFrom(MobilePart p)
        {
            State = p.State;
            ReadUtc = p.ReadUtc;
            WaitUntilUtc = p.WaitUntilUtc;
            Why = p.Why;
            WaitStatus = p.WaitStatus;
            Retried = p.Retried;
        }
    }

    // The parts of one phone, in the order they are asked for. Catalog is the report that adds the Settings catalog profiles;
    // Settings names the setting to blame in a policy that is not fine; Device is the name of the enrolment profile.
    public sealed class MobileParts
    {
        public const string ComplianceKey = "compliance", ProfilesKey = "profiles", CatalogKey = "catalog", AppsKey = "apps", SettingsKey = "settings", DeviceKey = "device";

        public readonly MobilePart Compliance = new MobilePart(ComplianceKey), Profiles = new MobilePart(ProfilesKey), Catalog = new MobilePart(CatalogKey),
            Apps = new MobilePart(AppsKey), Settings = new MobilePart(SettingsKey), Device = new MobilePart(DeviceKey);

        public MobilePart[] All
        {
            get { return new MobilePart[] { Compliance, Profiles, Catalog, Apps, Settings, Device }; }
        }

        // The parts the person sees as sections.
        public MobilePart[] Shown
        {
            get { return new MobilePart[] { Compliance, Profiles, Catalog, Apps }; }
        }

        public MobilePart Of(string key)
        {
            foreach (MobilePart p in All) if (p.Key == key) return p;
            return null;
        }

        public bool Any(MobilePartState state)
        {
            foreach (MobilePart p in All) if (p.State == state) return true;
            return false;
        }

        // A shown part that is asked for and has nothing to show yet: the phone is not judged on its details until it came.
        public bool FirstReadRunning
        {
            get
            {
                foreach (MobilePart p in Shown) if (p.State == MobilePartState.Reading && !p.Has) return true;
                return false;
            }
        }

        // The latest time a waiting part may be read again, or null when none waits.
        public DateTime? WaitUntilUtc
        {
            get
            {
                DateTime? t = null;
                foreach (MobilePart p in All)
                    if (p.State == MobilePartState.Waiting && p.WaitUntilUtc.HasValue && (!t.HasValue || p.WaitUntilUtc.Value > t.Value)) t = p.WaitUntilUtc;
                return t;
            }
        }
    }

    // One phone opened: its facts and the parts read for it. A part that could not be read adds one line to Problems
    // (with the permission it needs) and the detail is Partial; it is never an exception to the person.
    public sealed class MobileDetail
    {
        public MobileDevice Device;
        public readonly List<MobileApp> Apps = new List<MobileApp>();
        public readonly List<MobilePolicy> Profiles = new List<MobilePolicy>();
        public readonly List<MobilePolicy> Compliance = new List<MobilePolicy>();
        public readonly List<string> Problems = new List<string>();
        // How each part stands: read, being read, waiting for Microsoft Graph, or failed.
        public readonly MobileParts Parts = new MobileParts();
        // What each read of this phone did: endpoint, status, Graph's code and words (see MobileDiag).
        // The list knows its phone, so the phone's own names are taken out of Graph's words when they are shown or copied.
        public readonly MobileDiagLines Diag;
        // The profiles as each of their two reads gave them; Profiles is the two put together (GraphMobileSource).
        internal readonly List<MobilePolicy> FromStates = new List<MobilePolicy>(), FromCatalog = new List<MobilePolicy>();
        // Where a read in stages stands between two requests (GraphMobileSource). Not copied.
        internal object Job;
        // When the last read of this phone ended, whatever came of it (MobileReader).
        internal DateTime TriedUtc;

        public MobileDetail()
        {
            Diag = new MobileDiagLines(this);
        }

        // Set when Graph asked to wait during this read: the time it may be read again.
        public DateTime? WaitUntilUtc;
        public DateTime ReadUtc;
        // The enrolment profile as the read of the one phone gave it: the list often has none.
        public string EnrollmentProfile;

        public bool Partial
        {
            get { return Problems.Count > 0; }
        }

        // The detail as it is now, for another thread to show while this one is read on. Apps and policies are copied too.
        public MobileDetail Copy()
        {
            MobileDetail r = new MobileDetail();
            r.Device = Device;
            foreach (MobileApp a in Apps) r.Apps.Add(CopyOf(a));
            foreach (MobilePolicy p in Profiles) r.Profiles.Add(CopyOf(p));
            foreach (MobilePolicy p in Compliance) r.Compliance.Add(CopyOf(p));
            r.Problems.AddRange(Problems);
            MobilePart[] mine = Parts.All, theirs = r.Parts.All;
            for (int i = 0; i < mine.Length; i++) theirs[i].CopyFrom(mine[i]);
            r.Diag.AddRange(Diag);
            r.WaitUntilUtc = WaitUntilUtc;
            r.ReadUtc = ReadUtc;
            r.EnrollmentProfile = EnrollmentProfile;
            return r;
        }

        static MobileApp CopyOf(MobileApp a)
        {
            MobileApp x = new MobileApp();
            x.AppId = a.AppId; x.Name = a.Name; x.Kind = a.Kind; x.Intent = a.Intent; x.State = a.State; x.Code = a.Code; x.Detail = a.Detail; x.LastUtc = a.LastUtc;
            return x;
        }

        internal static MobilePolicy CopyOf(MobilePolicy p)
        {
            MobilePolicy x = new MobilePolicy();
            x.Id = p.Id; x.Name = p.Name; x.Kind = p.Kind; x.State = p.State; x.LastUtc = p.LastUtc; x.FromReport = p.FromReport;
            foreach (MobileSetting s in p.Settings)
            {
                MobileSetting y = new MobileSetting();
                y.Name = s.Name; y.Code = s.Code; y.Text = s.Text; y.State = s.State;
                x.Settings.Add(y);
            }
            return x;
        }
    }

    public sealed class MobileVerdict
    {
        public MobileGroup Group;
        // One line: why the phone is in this group.
        public string Reason;
        // The item to show first: an app or a policy name, or empty.
        public string Worst;
        // What put the phone in Needs attention or Waiting, as one of the MobileCause words; empty in the other groups.
        public string Cause = "";
        // False when only the list data was judged (compliance, check-in and enrolment age); apps and profiles were not looked at.
        public bool HasDetail;
        // The apps and profiles were read, but too long ago to judge on: HasDetail is false then.
        public bool Stale;
        // Nothing wrong in what was read, but a part of the phone could not be read: it is not shown as fine.
        public bool Partial;
        // The mark of a phone in Healthy. Only Fine may be green.
        public MobileMark Mark;
        // When the oldest problem began, for sorting inside a group. Null when not known.
        public DateTime? SinceUtc;
        // A phone in Not checked in that Intune also lists as not compliant (or in conflict or error). Said quietly: a phone
        // that is switched off cannot become compliant.
        public bool SilentNotCompliant;
    }
}
