namespace TrackVice
{
    using System;
    using Vice.Shared;

    // TrackVice's side of the version card that is the same in every Vice tool (src/VersionCard.cs): the answers of
    // AppUpdate in the words of the card, and what Update installs. The window's side is in Ui.VersionHost.cs.
    public static class VersionHost
    {
        public const string StateArg = "--update";
        // The states a picture can show with --update.
        public static readonly string[] ShotStates = { "checking", "uptodate", "available", "failed", "off", "managed", "noinstall", "waiting", "untrusted" };
        // ready is another word for available, and offline for failed.

        public static VersionCheck ToCard(AppUpdateInfo r)
        {
            if (r == null) return null;
            VersionCheck c = new VersionCheck();
            c.Latest = r.Latest;
            c.Newer = r.Error == null && r.Newer;
            c.Error = r.Error;
            c.Wait = r.Wait;
            c.CheckedUtc = r.CheckedUtc;
            return c;
        }

        // What Update installs after it looked at the release again: the new answer when it names a newer release, the
        // one on the card when the look failed, nothing when GitHub now says this is the latest version.
        public static AppUpdateInfo PickForInstall(AppUpdateInfo shown, AppUpdateInfo fresh)
        {
            if (fresh == null || fresh.Error != null) return shown;
            return fresh.Newer ? fresh : null;
        }

        // The why of no check at all here: every reason of the update gate except the policy, which the card shows by
        // itself as "Updates are managed by your organization".
        public static string Quiet(UpdateContext c)
        {
            if (c == null) return UpdateGate.NoWindow;
            bool policy = c.Policy;
            c.Policy = false;
            try { return UpdateGate.Reason(c); }
            finally { c.Policy = policy; }
        }

        // The made-up state of a picture: the card as it looks after the check, with no network. localNow is the local
        // time of the picture; the check is at 08:41 that day.
        public static void Shot(VersionCardModel m, string state, string version, DateTime localNow)
        {
            VersionCheck c = new VersionCheck();
            c.CheckedUtc = new DateTime(localNow.Year, localNow.Month, localNow.Day, 8, 41, 0, DateTimeKind.Local).ToUniversalTime();
            c.Latest = version;
            switch ((state ?? "").ToLowerInvariant())
            {
                case "checking": m.State = VersionCardState.Checking; return;
                case "offline":
                case "failed": c.Error = "GitHub could not be reached."; m.Last = c; m.State = VersionCardState.Failed; return;
                case "waiting":
                    c.Error = UpdateReasons.WaitText(new DateTime(localNow.Year, localNow.Month, localNow.Day, 10, 42, 0, DateTimeKind.Local).ToUniversalTime());
                    c.Wait = true;
                    m.Last = c;
                    m.State = VersionCardState.Failed;
                    return;
                case "untrusted": c.Error = UpdateReasons.NotTrusted; m.Last = c; m.State = VersionCardState.Failed; return;
                case "off": m.State = VersionCardState.Off; return;
                case "managed": m.State = VersionCardState.Managed; return;
                case "ready":
                case "available":
                case "noinstall":
                    c.Latest = NextMinor(version);
                    c.Newer = true;
                    m.Last = c;
                    m.State = VersionCardState.Available;
                    return;
                default: m.Last = c; m.State = VersionCardState.UpToDate; return;
            }
        }

        // 3.0.3 gives 3.1.0, for the picture of a newer version.
        public static string NextMinor(string version)
        {
            string[] p = (version ?? "").Split('.');
            int major, minor;
            if (p.Length < 2 || !int.TryParse(p[0], out major) || !int.TryParse(p[1], out minor)) return "3.1.0";
            return major + "." + (minor + 1) + ".0";
        }
    }
}
