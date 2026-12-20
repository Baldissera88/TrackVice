namespace TrackVice.Tests
{
    using System;
    using System.IO;
    using Vice.Shared;

    // TrackVice's side of the version card: AppUpdate's answers in the card's words, what Update installs, the quiet
    // places, the pictures, and that both Overview pages show the card.
    public static class VersionHostTests
    {
        public static void Run()
        {
            Answers();
            Pick();
            Quiet();
            Shots();
            Wired();
        }

        static AppUpdateInfo Info(string latest, bool newer, string error)
        {
            AppUpdateInfo r = new AppUpdateInfo();
            r.Latest = latest;
            r.Newer = newer;
            r.Error = error;
            r.CheckedUtc = new DateTime(2026, 12, 16, 7, 41, 0, DateTimeKind.Utc);
            return r;
        }

        static void Answers()
        {
            T.Check(VersionHost.ToCard(null) == null, "card: no answer gives none");
            VersionCheck c = VersionHost.ToCard(Info("3.1.0", true, null));
            T.Check(c.Latest == "3.1.0" && c.Newer && c.Error == null && c.CheckedUtc.Hour == 7, "card: a newer release");
            c = VersionHost.ToCard(Info(null, true, "GitHub could not be reached."));
            T.Check(!c.Newer && c.Error == "GitHub could not be reached.", "card: an error is never news");
            AppUpdateInfo wait = Info(null, false, UpdateReasons.WaitText(new DateTime(2026, 12, 16, 9, 42, 0, DateTimeKind.Utc)));
            wait.Wait = true;
            T.Check(VersionHost.ToCard(wait).Wait && !VersionHost.ToCard(Info(null, false, "GitHub could not be reached.")).Wait, "card: a limit of GitHub is a wait, not a failure");
        }

        static void Pick()
        {
            AppUpdateInfo shown = Info("3.1.0", true, null);
            AppUpdateInfo later = Info("3.1.1", true, null);
            T.Check(VersionHost.PickForInstall(shown, later) == later, "Update: the release looked at again is installed");
            T.Check(VersionHost.PickForInstall(shown, null) == shown, "Update: a look that failed keeps the card's release");
            T.Check(VersionHost.PickForInstall(shown, Info(null, false, "GitHub could not be reached.")) == shown, "Update: a look with an error keeps it too");
            T.Check(VersionHost.PickForInstall(shown, Info("3.0.3", false, null)) == null, "Update: nothing when GitHub now says this is the latest");
        }

        static void Quiet()
        {
            UpdateContext c = new UpdateContext();
            c.Window = true;
            c.Policy = true;
            T.Check(VersionHost.Quiet(c) == null && c.Policy, "card: the policy is not a quiet place, the card says it by itself");
            c.WinPE = true;
            T.Check(VersionHost.Quiet(c) == "No update check in Windows PE.", "card: Windows PE is quiet");
            c = new UpdateContext();
            T.Check(VersionHost.Quiet(c) == UpdateGate.NoWindow, "card: no window, no check");
            T.Check(VersionHost.Quiet(null) == UpdateGate.NoWindow, "card: no context, no check");
            foreach (string what in new string[] { "System", "TaskSequence", "Oobe", "Screenshot" })
            {
                UpdateContext q = new UpdateContext();
                q.Window = true;
                typeof(UpdateContext).GetField(what).SetValue(q, true);
                T.Check(VersionHost.Quiet(q) != null, "card: quiet when " + what);
            }
        }

        sealed class Host : IVersionHost
        {
            public string Product { get { return "TrackVice"; } }
            public string Version { get { return "3.0.3"; } }
            public string BuildDate { get { return "16 December 2026"; } }
            public bool IsMsi { get { return true; } }
            public VersionCardColors Colors { get { return new VersionCardColors(); } }
            public string Quiet { get { return null; } }
            public bool PolicyOff { get { return false; } }
            public bool InstallOff { get { return false; } }
            public bool CheckOn { get { return true; } }
            public string DismissedVersion { get { return ""; } set { } }
            public void CheckNow(Action<VersionCheck> done) { }
            public void Install(VersionCheck shown, Action<VersionCheck> resolved) { }
            public void WhatsNew() { }
        }

        static void Shots()
        {
            DateTime day = new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Local);
            string[] want = { "Checking for updates\u2026", "Up to date, checked at 08:41", "3.1.0 is ready", "GitHub could not be reached", "Update check is off", "Updates are managed by your organization", "3.1.0 is ready", "GitHub asked TrackVice to wait. It checks again after 10:42", "The connection to GitHub was not trusted. A proxy that inspects HTTPS may be in the way" };
            for (int k = 0; k < VersionHost.ShotStates.Length; k++)
            {
                VersionCardModel m = new VersionCardModel(new Host());
                VersionHost.Shot(m, VersionHost.ShotStates[k], "3.0.3", day);
                T.Eq(want[k], m.View().Status, "picture of the chip: " + VersionHost.ShotStates[k]);
            }
            VersionCardModel rd = new VersionCardModel(new Host());
            VersionHost.Shot(rd, "ready", "3.0.3", day);
            VersionCardModel of = new VersionCardModel(new Host());
            VersionHost.Shot(of, "offline", "3.0.3", day);
            T.Check(rd.State == VersionCardState.Available && rd.View().BarVisible && rd.View().BarText.EndsWith("3.1.0 is ready"), "picture of the bar: ready");
            T.Check(of.State == VersionCardState.Failed && of.View().Dot == ChipDot.Grey, "picture of the chip: offline");
            VersionCardModel d = new VersionCardModel(new Host());
            VersionHost.Shot(d, null, "3.0.3", day);
            T.Check(d.State == VersionCardState.UpToDate, "picture of the chip: up to date when no state is given");
            T.Check(VersionHost.NextMinor("3.0.3") == "3.1.0" && VersionHost.NextMinor("x") == "3.1.0" && VersionHost.NextMinor("4.9.1") == "4.10.0", "picture of the chip: the next version");
        }

        static string Src(string name)
        {
            return File.ReadAllText(Path.Combine("src", name));
        }

        static void Wired()
        {
            T.Check(Src("Ui.OverviewHost.cs").Contains("p.SetVersion(NewVersionChip(), NewVersionBar());"), "chip and bar on the classic Overview");
            T.Check(Src("Ui.V3Overview.cs").Contains("p.SetVersion(NewVersionChip(), NewVersionBar());"), "chip and bar on the new Overview");
            T.Check(Src("Ui.VersionHost.cs").Contains("OpenSettings(SettingsCatalog.Updates, null)"), "the chip opens Settings > Updates");
            string up = Src("Ui.AppUpdate.cs");
            T.Check(up.Contains("OpenVersionCard();") && !up.Contains("FirstCheckAfter.TotalMilliseconds"), "the check at open is the card's, with no delay");
            T.Check(Src("Ui.VersionHost.cs").Contains("if (start.Shot != null) return;"), "no check in a picture");
        }
    }
}
