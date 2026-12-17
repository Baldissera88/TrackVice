// The tests of the version card. This file is the same in every Vice tool: each tool's test runner calls
// Vice.Shared.Tests.VersionCardTests.Run with its own check function.
namespace Vice.Shared.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Security.Cryptography;
    using System.Text;
    using Vice.Shared;

    public static class VersionCardTests
    {
        // The SHA-256 of the shared files, with \r\n read as \n. A change to them changes these, in every tool at once:
        // sha256sum src/VersionCard.cs src/Ui.VersionCard.cs
        public const string ModelSha = "5b9507e749ca62f6d36c3c0bc8b33443e88634ecac8288b29a32ea3eed004b1c";
        public const string CardSha = "f269f1b0133bcd8206a3c8bb84531adec9ed62fc7eb15fed0be3c3db4f4390bc";

        static Action<bool, string> check;

        sealed class Host : IVersionHost
        {
            public string QuietText;
            public bool Policy, NoInstall, On = true, Throw;
            public int Checks, Installs, News;
            public Action<VersionCheck> Pending;
            public Action<VersionCheck> PendingInstall;
            public VersionCheck InstallShown;

            public string Product { get { return "Contoso"; } }
            public string Version { get { return "3.0.3"; } }
            public string BuildDate { get { return "16 December 2026"; } }
            public bool IsMsi { get { return true; } }
            public VersionCardColors Colors { get { return new VersionCardColors(); } }
            public string Quiet { get { return QuietText; } }
            public bool PolicyOff { get { return Policy; } }
            public bool InstallOff { get { return NoInstall; } }
            public bool CheckOn { get { return On; } }

            public void CheckNow(Action<VersionCheck> done)
            {
                Checks++;
                if (Throw) throw new InvalidOperationException("GitHub could not be reached.");
                Pending = done;
            }

            public void Install(VersionCheck shown, Action<VersionCheck> resolved)
            {
                Installs++;
                InstallShown = shown;
                PendingInstall = resolved;
            }

            public void WhatsNew() { News++; }
        }

        static void Check(bool ok, string what) { check(ok, "version card: " + what); }

        static VersionCheck Found(string latest, bool newer, DateTime utc)
        {
            VersionCheck c = new VersionCheck();
            c.Latest = latest;
            c.Newer = newer;
            c.CheckedUtc = utc;
            return c;
        }

        static VersionCheck Failed(string error)
        {
            VersionCheck c = new VersionCheck();
            c.Error = error;
            return c;
        }

        static string Actions(VersionCardView v)
        {
            List<string> l = new List<string>();
            foreach (VersionCardAction a in v.Actions) l.Add(VersionCardView.Label(a));
            return string.Join("|", l.ToArray());
        }

        public static void Run(Action<bool, string> checkFunction)
        {
            check = checkFunction;
            Words();
            AtOpen();
            OneAtATime();
            SixHours();
            States();
            Install();
            Quiet();
            Robust();
            Same();
        }

        static void Words()
        {
            Check(VersionCardModel.InstalledText("3.1.0", true, "16 December 2026") == "Installed: 3.1.0 (MSI), 16 December 2026", "installed line of the MSI");
            Check(VersionCardModel.InstalledText("3.1.0", false, "") == "Installed: 3.1.0 (exe)", "installed line of the exe without a build date");
            DateTime local = new DateTime(2026, 12, 16, 8, 41, 0, DateTimeKind.Local);
            Check(VersionCardModel.ClockText(local.ToUniversalTime()) == "08:41", "the time of the check in local time, 24 hours");
            Check(VersionCardView.Label(VersionCardAction.Update) == "Update" && VersionCardView.Label(VersionCardAction.WhatsNew) == "What's new"
                && VersionCardView.Label(VersionCardAction.CheckAgain) == "Check again" && VersionCardView.Label(VersionCardAction.CheckNow) == "Check now", "button words");
        }

        // The window opens: the check runs at once, every start, without waiting for an earlier check to be old.
        static void AtOpen()
        {
            Host h = new Host();
            VersionCardModel m = new VersionCardModel(h);
            int changed = 0;
            m.Changed += delegate { changed++; };
            Check(m.View().Status == "Not checked yet", "before the window opens");
            Check(m.Opened() && h.Checks == 1 && m.State == VersionCardState.Checking, "checks as soon as the window opens");
            VersionCardView v = m.View();
            Check(v.Status == "Checking for updates\u2026" && v.Busy && !v.CheckNowEnabled && Actions(v) == "Check now", "checking: words, Check now shown but not pressable");
            DateTime at = new DateTime(2026, 12, 16, 8, 41, 0, DateTimeKind.Local).ToUniversalTime();
            h.Pending(Found("3.0.3", false, at));
            v = m.View();
            Check(m.State == VersionCardState.UpToDate && v.Status == "Up to date, checked at 08:41" && v.Tone == 1 && Actions(v) == "Check now" && v.CheckNowEnabled, "up to date");
            Check(v.Installed == "Installed: 3.0.3 (MSI), 16 December 2026", "installed line on the card");
            Check(changed >= 2, "the card is told to draw again");

            // A second window, or the next start, a minute later: it checks again.
            Host h2 = new Host();
            VersionCardModel m2 = new VersionCardModel(h2);
            m2.UtcNow = delegate { return at.AddMinutes(1); };
            Check(m2.Opened() && h2.Checks == 1, "no skip because a check was recent");
        }

        static void OneAtATime()
        {
            Host h = new Host();
            VersionCardModel m = new VersionCardModel(h);
            m.Opened();
            Check(!m.CheckNow() && !m.Opened() && !m.Tick() && h.Checks == 1 && m.InFlight, "one check in flight at a time");
            Action<VersionCheck> first = h.Pending;
            first(Found("3.0.3", false, DateTime.UtcNow));
            first(Found("9.9.9", true, DateTime.UtcNow));
            Check(m.State == VersionCardState.UpToDate && !m.InFlight, "a second answer to the same check is ignored");
            Check(m.CheckNow() && h.Checks == 2, "Check now after the answer asks again");

            // The answer comes back through Post, on the UI thread.
            Host h2 = new Host();
            VersionCardModel m2 = new VersionCardModel(h2);
            List<Action> queue = new List<Action>();
            m2.Post = delegate (Action a) { queue.Add(a); };
            m2.Opened();
            h2.Pending(Found("3.0.3", false, DateTime.UtcNow));
            Check(m2.State == VersionCardState.Checking && queue.Count == 1, "the answer waits for the UI thread");
            queue[0]();
            Check(m2.State == VersionCardState.UpToDate, "and is shown there");
        }

        static void SixHours()
        {
            Host h = new Host();
            VersionCardModel m = new VersionCardModel(h);
            DateTime now = new DateTime(2026, 12, 16, 7, 0, 0, DateTimeKind.Utc);
            m.UtcNow = delegate { return now; };
            m.Opened();
            h.Pending(Found("3.0.3", false, now));
            now = now.AddHours(5).AddMinutes(59);
            Check(!m.Tick() && h.Checks == 1, "no check before 6 hours");
            now = now.AddMinutes(1);
            Check(m.Tick() && h.Checks == 2, "a check every 6 hours while open");
            h.Pending(Found("3.0.3", false, now));
            now = now.AddMinutes(-30);
            Check(m.Tick() && h.Checks == 3, "a clock set back does not stop the checks");
            Check(VersionCardModel.Every == TimeSpan.FromHours(6), "6 hours");
        }

        static void States()
        {
            Host h = new Host();
            VersionCardModel m = new VersionCardModel(h);
            m.Opened();
            h.Pending(Found("3.1.0", true, DateTime.UtcNow));
            VersionCardView v = m.View();
            Check(v.Status == "3.1.0 is ready" && v.Tone == 2 && Actions(v) == "Update|What's new|Check now", "a newer version: Update, What's new, Check now");
            m.Press(VersionCardAction.WhatsNew);
            Check(h.News == 1, "What's new asks the host");

            // A failed check later keeps the newer version on the card.
            m.CheckNow();
            h.Pending(Failed("GitHub could not be reached."));
            Check(m.State == VersionCardState.Available && m.View().Status == "3.1.0 is ready", "a failed check keeps the news");

            Host f = new Host();
            VersionCardModel mf = new VersionCardModel(f);
            mf.Opened();
            f.Pending(Failed("GitHub could not be reached."));
            v = mf.View();
            Check(v.Status == "GitHub could not be reached" && v.Tone == 3 && Actions(v) == "Check again" && v.CheckNowEnabled, "failed: Check again");
            mf.Press(VersionCardAction.CheckAgain);
            Check(f.Checks == 2, "Check again asks again");
            f.Pending(Failed("No release has been published yet."));
            Check(mf.View().Status == "No release has been published yet", "another reason is said as it is");

            Host off = new Host();
            off.On = false;
            VersionCardModel mo = new VersionCardModel(off);
            Check(!mo.Opened() && off.Checks == 0 && mo.State == VersionCardState.Off, "setting off: no check at the start");
            v = mo.View();
            Check(v.Status == "Update check is off" && v.CheckNowEnabled && Actions(v) == "Check now", "setting off: Check now still asks");
            Check(!mo.Tick() && off.Checks == 0, "setting off: no check every 6 hours");
            Check(mo.CheckNow() && off.Checks == 1, "setting off: Check now asks");
            off.Pending(Found("3.1.0", true, DateTime.UtcNow));
            mo.Refresh();
            Check(mo.State == VersionCardState.Available, "setting off later keeps the last answer");
            off.On = true;
            mo.Refresh();
            Check(mo.State == VersionCardState.Available, "setting on again keeps it too");
        }

        static void Install()
        {
            Host h = new Host();
            VersionCardModel m = new VersionCardModel(h);
            m.Opened();
            h.Pending(Found("3.1.0", true, DateTime.UtcNow));
            Check(m.Install() && h.Installs == 1 && h.InstallShown.Latest == "3.1.0", "Update asks the host with the release on the card");
            VersionCardView v = m.View();
            Check(m.State == VersionCardState.Resolving && v.Busy && v.Status == "Looking at 3.1.0 again\u2026", "Update looks at the release again");
            Check(!m.Install() && !m.CheckNow() && h.Installs == 1 && h.Checks == 1, "nothing else while it looks");
            h.PendingInstall(Found("3.1.1", true, DateTime.UtcNow));
            Check(m.State == VersionCardState.Available && m.View().Status == "3.1.1 is ready", "the new look replaces the card's release");
            m.Install();
            h.PendingInstall(null);
            Check(m.State == VersionCardState.Available && m.View().Status == "3.1.1 is ready" && !m.InFlight, "a failed look keeps the card as it was");
            m.Install();
            h.PendingInstall(Found("3.0.3", false, DateTime.UtcNow));
            Check(m.State == VersionCardState.UpToDate, "GitHub now says this is the latest: up to date");
            Check(!m.Install() && h.Installs == 3, "no Update without a newer version");

            Host n = new Host();
            n.NoInstall = true;
            VersionCardModel mn = new VersionCardModel(n);
            mn.Opened();
            n.Pending(Found("3.1.0", true, DateTime.UtcNow));
            v = mn.View();
            Check(Actions(v) == "What's new|Check now" && v.Detail == "Updates are managed by your organization.", "DisableUpdateInstall: no Update, the organization manages it");
            Check(!mn.Install() && n.Installs == 0, "DisableUpdateInstall: nothing installs");
        }

        static void Quiet()
        {
            Host q = new Host();
            q.QuietText = "No update check in Windows PE.";
            VersionCardModel m = new VersionCardModel(q);
            Check(!m.Opened() && !m.Tick() && !m.CheckNow() && q.Checks == 0, "quiet: nothing is asked, not even Check now");
            VersionCardView v = m.View();
            Check(m.State == VersionCardState.Quiet && v.Status == "No update check in Windows PE" && !v.CheckNowEnabled && Actions(v) == "Check now", "quiet: says why, Check now shown but off");

            Host p = new Host();
            p.Policy = true;
            VersionCardModel mp = new VersionCardModel(p);
            Check(!mp.Opened() && !mp.CheckNow() && p.Checks == 0, "DisableUpdateCheck: nothing is asked");
            v = mp.View();
            Check(v.Status == "Updates are managed by your organization" && !v.CheckNowEnabled, "DisableUpdateCheck: the organization manages updates");
            p.Policy = false;
            mp.Refresh();
            Check(mp.State == VersionCardState.NotChecked, "policy removed: back to not checked");
            Check(mp.CheckNow() && p.Checks == 1, "and Check now asks again");

            // A policy that comes while a newer version is on the card: no Update.
            Host p2 = new Host();
            VersionCardModel m2 = new VersionCardModel(p2);
            m2.Opened();
            p2.Pending(Found("3.1.0", true, DateTime.UtcNow));
            p2.Policy = true;
            Check(!m2.Install() && p2.Installs == 0, "no install once the policy is set");
        }

        static void Robust()
        {
            Host h = new Host();
            h.Throw = true;
            VersionCardModel m = new VersionCardModel(h);
            m.Opened();
            Check(m.State == VersionCardState.Failed && !m.InFlight && m.View().Status == "GitHub could not be reached", "a host that throws: failed, and the next check may run");
            h.Throw = false;
            Check(m.CheckNow() && h.Checks == 2, "the next check runs");
            h.Pending(null);
            Check(m.State == VersionCardState.Failed, "no answer at all: failed");
            bool threw = false;
            try { new VersionCardModel(null); }
            catch (ArgumentNullException) { threw = true; }
            Check(threw, "a host is needed");
            Host l = new Host();
            VersionCardModel ml = new VersionCardModel(l);
            ml.Learned(Found("3.1.0", true, DateTime.UtcNow));
            Check(ml.State == VersionCardState.Available, "a check from Settings shows on the card");
            ml.Learned(Failed("GitHub could not be reached."));
            Check(ml.State == VersionCardState.Available, "and a failed one from Settings keeps the news");
        }

        // The shared files are the same in every tool.
        static void Same()
        {
            Check(Sha("src/VersionCard.cs") == ModelSha, "src/VersionCard.cs is the shared version (" + Sha("src/VersionCard.cs") + ")");
            Check(Sha("src/Ui.VersionCard.cs") == CardSha, "src/Ui.VersionCard.cs is the shared version (" + Sha("src/Ui.VersionCard.cs") + ")");
        }

        public static string Sha(string path)
        {
            if (!File.Exists(path)) return "missing";
            byte[] b = Encoding.UTF8.GetBytes(File.ReadAllText(path).Replace("\r\n", "\n"));
            using (SHA256 s = SHA256.Create())
            {
                StringBuilder sb = new StringBuilder();
                foreach (byte x in s.ComputeHash(b)) sb.Append(x.ToString("x2"));
                return sb.ToString();
            }
        }
    }
}
