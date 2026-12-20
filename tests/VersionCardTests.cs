// The tests of the version chip and bar. This file is the same in every Vice tool: each tool's test runner calls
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
        public const string ModelSha = "16aa18427bee4656ef54236863f8319f06a36ffdff1f640302738f61d2f16b6a";
        public const string CardSha = "d79aafae56e60b1e33e8ba4bd5be49d4ef2bcc8e01951f78e76b689fec3c8d5b";

        static Action<bool, string> check;

        sealed class Host : IVersionHost
        {
            public string QuietText;
            public bool Policy, NoInstall, On = true, Throw;
            public string Dismissed = "";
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
            public string DismissedVersion { get { return Dismissed; } set { Dismissed = value; } }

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
            foreach (VersionCardAction a in v.BarActions) l.Add(VersionCardView.Label(a));
            return string.Join("|", l.ToArray());
        }

        public static void Run(Action<bool, string> checkFunction)
        {
            check = checkFunction;
            Words();
            ChipStates();
            Bar();
            Dismissal();
            Keyboard();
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
                && VersionCardView.Label(VersionCardAction.CheckAgain) == "Check again" && VersionCardView.Label(VersionCardAction.CheckNow) == "Check now"
                && VersionCardView.Label(VersionCardAction.Dismiss) == "Not now", "button words");
        }

        // The chip: the dot, the colour (accent for news), the tooltip and the name for a screen reader, for every state.
        static void ChipStates()
        {
            DateTime at = new DateTime(2026, 12, 16, 9, 14, 0, DateTimeKind.Local).ToUniversalTime();
            Host h = new Host();
            VersionCardModel m = new VersionCardModel(h);
            VersionCardView v = m.View();
            Check(v.ChipText == "3.0.3" && v.Dot == ChipDot.None && !v.ChipNews, "chip: the version, and no dot before the first check");
            m.Opened();
            v = m.View();
            Check(v.Dot == ChipDot.Checking && !v.ChipNews && v.ChipTip == "Checking for updates\u2026", "chip: checking pulses, tooltip says so");
            h.Pending(Found("3.0.3", false, at));
            v = m.View();
            Check(v.Dot == ChipDot.Ok && !v.ChipNews && v.ChipTip == "Up to date, checked at 09:14" && v.ChipText == "3.0.3", "chip: up to date is green, tooltip with the time");
            Check(v.ChipName == "Contoso 3.0.3. Up to date, checked at 09:14", "chip: the name for a screen reader has the product, version and state");
            m.CheckNow();
            h.Pending(Found("3.1.0", true, at));
            v = m.View();
            Check(v.Dot == ChipDot.News && v.ChipNews && v.ChipTip == "3.1.0 is ready" && v.ChipText == "3.0.3", "chip: a newer version uses the accent, the chip still shows the installed version");
            m.Install();
            v = m.View();
            Check(v.Dot == ChipDot.Checking && v.ChipNews && v.ChipTip == "Looking at 3.1.0 again\u2026", "chip: looking again pulses in the accent");
            h.PendingInstall(null);

            Host f = new Host();
            VersionCardModel mf = new VersionCardModel(f);
            mf.Opened();
            f.Pending(Failed("GitHub could not be reached."));
            v = mf.View();
            Check(v.Dot == ChipDot.Grey && !v.ChipNews && v.ChipTip == "GitHub could not be reached.", "chip: could not check is grey, with the reason in the tooltip only");
            VersionCheck wait = Failed("GitHub asked Contoso to wait. It checks again after 10:42.");
            wait.Wait = true;
            mf.CheckNow();
            f.Pending(wait);
            v = mf.View();
            Check(v.Dot == ChipDot.Grey && v.ChipTip == "GitHub asked Contoso to wait. It checks again after 10:42." && !v.BarVisible, "chip: a wait is grey, tooltip with the time, no bar");
            mf.CheckNow();
            f.Pending(Failed(""));
            Check(mf.View().ChipTip == "GitHub could not be reached.", "chip: no reason given, the usual words");

            Host off = new Host();
            off.On = false;
            VersionCardModel mo = new VersionCardModel(off);
            mo.Opened();
            v = mo.View();
            Check(v.Dot == ChipDot.None && v.ChipTip == "Update check is off" && v.ChipText == "3.0.3", "chip: the setting off has no dot");
            Host pol = new Host();
            pol.Policy = true;
            VersionCardModel mp = new VersionCardModel(pol);
            mp.Opened();
            v = mp.View();
            Check(v.Dot == ChipDot.None && v.ChipTip == "Updates are managed by your organization", "chip: the policy has no dot");
            Host q = new Host();
            q.QuietText = "No update check in Windows PE.";
            VersionCardModel mq = new VersionCardModel(q);
            mq.Opened();
            Check(mq.View().Dot == ChipDot.None && mq.View().ChipTip == "No update check in Windows PE", "chip: a blocked context has no dot");
        }

        // The bar: only for a newer release, with its words and buttons.
        static void Bar()
        {
            Host h = new Host();
            VersionCardModel m = new VersionCardModel(h);
            Check(!m.View().BarVisible, "bar: not before a check");
            m.Opened();
            Check(!m.View().BarVisible, "bar: not while checking");
            h.Pending(Found("3.0.3", false, DateTime.UtcNow));
            Check(!m.View().BarVisible && Actions(m.View()) == "", "bar: not when up to date");
            m.CheckNow();
            h.Pending(Failed("GitHub could not be reached."));
            Check(!m.View().BarVisible, "bar: not when the check failed");
            m.CheckNow();
            h.Pending(Found("3.3.0", true, DateTime.UtcNow));
            VersionCardView v = m.View();
            Check(v.BarVisible && v.BarText == "Contoso 3.3.0 is ready" && Actions(v) == "What's new|Update|Not now", "bar: the words and the buttons of a ready release");
            m.Install();
            v = m.View();
            Check(v.BarVisible && v.BarText == "Looking at 3.3.0 again\u2026", "bar: stays while Update looks again");
            h.PendingInstall(Found("3.3.0", true, DateTime.UtcNow));
            Check(m.View().BarVisible && m.View().BarText == "Contoso 3.3.0 is ready", "bar: back to its words after the look");
            m.Install();
            h.PendingInstall(Found("3.0.3", false, DateTime.UtcNow));
            Check(!m.View().BarVisible, "bar: gone when the release is no longer newer");
            Host off = new Host();
            off.On = false;
            VersionCardModel mo = new VersionCardModel(off);
            mo.CheckNow();
            off.Pending(Found("3.3.0", true, DateTime.UtcNow));
            mo.Opened();
            Check(mo.View().BarVisible, "bar: the news stays when the check is turned off later");
        }

        // The X: hides the bar for that version, shows it again for a newer one, and is kept by the host.
        static void Dismissal()
        {
            Check(VersionCardModel.IsDismissed("3.3.0", "3.3.0"), "dismissed: the same version is hidden");
            Check(!VersionCardModel.IsDismissed("3.3.0", "3.3.1"), "dismissed: a newer patch shows");
            Check(!VersionCardModel.IsDismissed("3.3.0", "3.4.0") && !VersionCardModel.IsDismissed("3.3.0", "4.0.0"), "dismissed: a newer minor or major shows");
            Check(VersionCardModel.IsDismissed("3.3.1", "3.3.0"), "dismissed: an older release stays hidden");
            Check(!VersionCardModel.IsDismissed("3.9.0", "3.10.0") && VersionCardModel.IsDismissed("3.10.0", "3.9.0"), "dismissed: numbers, not text");
            Check(VersionCardModel.IsDismissed("3.3", "3.3.0") && VersionCardModel.IsDismissed("v3.3.0", "3.3.0"), "dismissed: 3.3 is 3.3.0, a leading v is ignored");
            Check(!VersionCardModel.IsDismissed("", "3.3.0") && !VersionCardModel.IsDismissed(null, "3.3.0") && !VersionCardModel.IsDismissed("3.3.0", ""), "dismissed: nothing dismissed shows the bar");
            Check(VersionCardModel.IsDismissed("beta", "beta") && !VersionCardModel.IsDismissed("beta", "3.3.0"), "dismissed: text that is no version hides only itself");
            Check(VersionCardModel.CompareVersions("3.0.3", "3.1.0") < 0 && VersionCardModel.CompareVersions("3.1.0", "3.0.3") > 0 && VersionCardModel.CompareVersions("3.1", "3.1.0") == 0, "versions are compared part by part");

            Host h = new Host();
            VersionCardModel m = new VersionCardModel(h);
            int changed = 0;
            m.Changed += delegate { changed++; };
            Check(!m.Dismiss(), "no X before there is news");
            m.Opened();
            h.Pending(Found("3.3.0", true, DateTime.UtcNow));
            Check(m.View().BarVisible, "news: the bar shows");
            int before = changed;
            m.Press(VersionCardAction.Dismiss);
            Check(h.Dismissed == "3.3.0" && !m.View().BarVisible && changed > before, "X: the host keeps 3.3.0, the bar is gone, the page is told");
            Check(m.View().Dot == ChipDot.News && m.View().ChipNews && m.State == VersionCardState.Available, "X: the chip still says a version is ready");
            m.CheckNow();
            h.Pending(Found("3.3.0", true, DateTime.UtcNow));
            Check(!m.View().BarVisible, "X: the same release found again stays hidden");
            m.CheckNow();
            h.Pending(Found("3.3.1", true, DateTime.UtcNow));
            Check(m.View().BarVisible && m.View().BarText == "Contoso 3.3.1 is ready", "X: 3.3.1 shows the bar again");
            Check(m.Dismiss() && h.Dismissed == "3.3.1", "X: and it keeps 3.3.1");

            // A new start with the version kept by the host.
            Host h2 = new Host();
            h2.Dismissed = "3.3.0";
            VersionCardModel m2 = new VersionCardModel(h2);
            m2.Opened();
            h2.Pending(Found("3.3.0", true, DateTime.UtcNow));
            Check(!m2.View().BarVisible && m2.View().ChipNews, "next start: the kept version keeps the bar away");
            Host h3 = new Host();
            h3.Dismissed = "3.3.0";
            VersionCardModel m3 = new VersionCardModel(h3);
            m3.Opened();
            h3.Pending(Found("3.4.0", true, DateTime.UtcNow));
            Check(m3.View().BarVisible, "next start: a newer version shows it");
        }

        // The keys: Enter and Space press the chip and the buttons of the bar; Left and Right move between the buttons.
        static void Keyboard()
        {
            Check(VersionChip.IsActivationKey(System.Windows.Forms.Keys.Enter) && VersionChip.IsActivationKey(System.Windows.Forms.Keys.Space), "chip: Enter and Space press it");
            Check(!VersionChip.IsActivationKey(System.Windows.Forms.Keys.A) && !VersionChip.IsActivationKey(System.Windows.Forms.Keys.Escape) && !VersionChip.IsActivationKey(System.Windows.Forms.Keys.Tab), "chip: other keys do not");
            Check(!VersionChip.IsActivationKey(System.Windows.Forms.Keys.Enter | System.Windows.Forms.Keys.Control), "chip: Ctrl+Enter is left to the window");
            Check(VersionBar.IsPressKey(System.Windows.Forms.Keys.Space) && !VersionBar.IsPressKey(System.Windows.Forms.Keys.Down), "bar: Enter and Space press the button");
            Check(VersionBar.NextFocus(0, 3, System.Windows.Forms.Keys.Right) == 1 && VersionBar.NextFocus(2, 3, System.Windows.Forms.Keys.Right) == 2, "bar: Right moves and stops at the last button");
            Check(VersionBar.NextFocus(2, 3, System.Windows.Forms.Keys.Left) == 1 && VersionBar.NextFocus(0, 3, System.Windows.Forms.Keys.Left) == 0 && VersionBar.NextFocus(-1, 3, System.Windows.Forms.Keys.Left) == 0, "bar: Left moves and stops at the first button");
            Check(VersionBar.NextFocus(0, 0, System.Windows.Forms.Keys.Right) == -1, "bar: no buttons, no focus");
            // The controls are real: a chip is focusable, has a name and the role of a button. Needs a screen, which a test
            // run on Linux has only under xvfb-run.
            if (Environment.OSVersion.Platform != PlatformID.Win32NT && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY"))) return;
            Host h = new Host();
            VersionCardModel m = new VersionCardModel(h);
            m.Opened();
            h.Pending(Found("3.0.3", false, new DateTime(2026, 12, 16, 9, 14, 0, DateTimeKind.Local).ToUniversalTime()));
            using (VersionChip chip = new VersionChip(m))
            using (VersionBar bar = new VersionBar(m))
            {
                Check(chip.TabStop && chip.AccessibleRole == System.Windows.Forms.AccessibleRole.PushButton && chip.AccessibleName == "Contoso 3.0.3. Up to date, checked at 09:14", "chip: focusable, a button, with a name");
                Check(chip.Measure().Width > chip.Measure().Height && !bar.Wanted && bar.Measure(800) == 0, "chip is a pill; the bar has no room when there is no news");
                m.CheckNow();
                h.Pending(Found("3.3.0", true, DateTime.UtcNow));
                Check(bar.Wanted && bar.Measure(800) >= 32 && bar.Measure(800) <= 40 && bar.AccessibleName == "Contoso 3.3.0 is ready" && bar.TabStop, "bar: one line of 32 to 40 pixels, with a name");
                Check(bar.AccessibleDescription == "Buttons: What's new, Update, Not now", "bar: the buttons are named for a screen reader");
                m.Dismiss();
                Check(!bar.Wanted && bar.Measure(800) == 0, "bar: gone after the X, with no room");
            }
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
            Check(v.Status == "Checking for updates\u2026" && v.Busy && v.Dot == ChipDot.Checking && !v.BarVisible, "checking: words, a pulsing dot, no bar");
            DateTime at = new DateTime(2026, 12, 16, 8, 41, 0, DateTimeKind.Local).ToUniversalTime();
            h.Pending(Found("3.0.3", false, at));
            v = m.View();
            Check(m.State == VersionCardState.UpToDate && v.Status == "Up to date, checked at 08:41" && v.Tone == 1 && v.Dot == ChipDot.Ok && !v.BarVisible, "up to date");
            Check(v.Installed == "Installed: 3.0.3 (MSI), 16 December 2026", "installed line");
            Check(changed >= 2, "the chip is told to draw again");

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
            Check(v.Status == "3.1.0 is ready" && v.Tone == 2 && Actions(v) == "What's new|Update|Not now", "a newer version: What's new, Update, Not now");
            m.Press(VersionCardAction.WhatsNew);
            Check(h.News == 1, "What's new asks the host");

            // A failed check later keeps the newer version on the card.
            m.CheckNow();
            h.Pending(Failed("GitHub could not be reached."));
            Check(m.State == VersionCardState.Available && m.View().Status == "3.1.0 is ready", "a failed check keeps the news");
            Check(m.View().BarVisible && m.View().Dot == ChipDot.News, "and the bar");

            Host f = new Host();
            VersionCardModel mf = new VersionCardModel(f);
            mf.Opened();
            f.Pending(Failed("GitHub could not be reached."));
            v = mf.View();
            Check(v.Status == "GitHub could not be reached" && v.Tone == 3 && v.Dot == ChipDot.Grey && !v.BarVisible, "failed: a grey dot, no bar");
            mf.Press(VersionCardAction.CheckAgain);
            Check(f.Checks == 2, "Check again asks again");
            f.Pending(Failed("No release has been published yet."));
            Check(mf.View().Status == "No release has been published yet", "another reason is said as it is");
            VersionCheck wait = Failed("GitHub asked LogVice to wait. It checks again after 10:42.");
            wait.Wait = true;
            mf.CheckNow();
            f.Pending(wait);
            v = mf.View();
            Check(v.Status == "GitHub asked LogVice to wait. It checks again after 10:42" && v.Tone == 0 && v.Dot == ChipDot.Grey, "a wait is said quietly, not as a failure");
            mf.CheckNow();
            f.Pending(Failed("The proxy asked for a sign-in, so GitHub could not be reached."));
            Check(mf.View().Status == "The proxy asked for a sign-in, so GitHub could not be reached" && mf.View().Tone == 3, "a reason with the word reached is said as it is");
            mf.Opened();
            Check(!mf.Manual, "an automatic check is not manual");
            f.Pending(Failed("x"));
            mf.CheckNow();
            Check(mf.Manual, "Check now is manual");
            f.Pending(Failed("x"));

            Host off = new Host();
            off.On = false;
            VersionCardModel mo = new VersionCardModel(off);
            Check(!mo.Opened() && off.Checks == 0 && mo.State == VersionCardState.Off, "setting off: no check at the start");
            v = mo.View();
            Check(v.Status == "Update check is off" && v.Dot == ChipDot.None, "setting off: no dot");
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
            Check(m.Install() && h.Installs == 1 && h.InstallShown.Latest == "3.1.0", "Update asks the host with the release shown");
            VersionCardView v = m.View();
            Check(m.State == VersionCardState.Resolving && v.Busy && v.Status == "Looking at 3.1.0 again\u2026", "Update looks at the release again");
            Check(!m.Install() && !m.CheckNow() && h.Installs == 1 && h.Checks == 1, "nothing else while it looks");
            h.PendingInstall(Found("3.1.1", true, DateTime.UtcNow));
            Check(m.State == VersionCardState.Available && m.View().Status == "3.1.1 is ready", "the new look replaces the release shown");
            m.Install();
            h.PendingInstall(null);
            Check(m.State == VersionCardState.Available && m.View().Status == "3.1.1 is ready" && !m.InFlight, "a failed look keeps what was shown");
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
            Check(Actions(v) == "What's new|Not now" && v.BarText.EndsWith("Your organization manages updates."), "DisableUpdateInstall: no Update, the organization manages it");
            Check(!mn.Install() && n.Installs == 0, "DisableUpdateInstall: nothing installs");
        }

        static void Quiet()
        {
            Host q = new Host();
            q.QuietText = "No update check in Windows PE.";
            VersionCardModel m = new VersionCardModel(q);
            Check(!m.Opened() && !m.Tick() && !m.CheckNow() && q.Checks == 0, "quiet: nothing is asked, not even Check now");
            VersionCardView v = m.View();
            Check(m.State == VersionCardState.Quiet && v.Status == "No update check in Windows PE" && v.Dot == ChipDot.None && !v.BarVisible, "quiet: says why, no dot");

            Host p = new Host();
            p.Policy = true;
            VersionCardModel mp = new VersionCardModel(p);
            Check(!mp.Opened() && !mp.CheckNow() && p.Checks == 0, "DisableUpdateCheck: nothing is asked");
            v = mp.View();
            Check(v.Status == "Updates are managed by your organization" && v.Dot == ChipDot.None && v.ChipTip == v.Status, "DisableUpdateCheck: the organization manages updates, no dot");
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
            Check(ml.State == VersionCardState.Available, "a check from Settings shows on the chip");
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
