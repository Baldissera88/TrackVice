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

    // One phone opened: its facts and the three parts read for it. A part that could not be read adds one line to Problems
    // (with the permission it needs) and the detail is Partial; it is never an exception to the person.
    public sealed class MobileDetail
    {
        public MobileDevice Device;
        public readonly List<MobileApp> Apps = new List<MobileApp>();
        public readonly List<MobilePolicy> Profiles = new List<MobilePolicy>();
        public readonly List<MobilePolicy> Compliance = new List<MobilePolicy>();
        public readonly List<string> Problems = new List<string>();
        // What each read of this phone did: endpoint, status, Graph's code and words (see MobileDiag).
        // The list knows its phone, so the phone's own names are taken out of Graph's words when they are shown or copied.
        public readonly MobileDiagLines Diag;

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
    }
}
