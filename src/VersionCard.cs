// The version of the Vice tools and the answer of the update check: a small chip after the title of the page, and a slim
// bar that shows only when a newer release is ready. This file is the same in every Vice tool. Change it in one, copy it
// to all, and update the hash in tests/VersionCardTests.cs (sha256sum src/VersionCard.cs src/Ui.VersionCard.cs). What
// differs per tool is in its own adapter file (VersionHost.cs or Ui.VersionHost.cs). No WinForms here, so the tests of
// every tool can build it.
namespace Vice.Shared
{
    using System;
    using System.Globalization;

    public enum VersionCardState
    {
        // Before the first check of this start.
        NotChecked,
        Checking,
        UpToDate,
        Available,
        Failed,
        // The setting Check for updates is off. Check now still asks.
        Off,
        // The policy DisableUpdateCheck is set. Nothing is asked.
        Managed,
        // No check here at all: a screenshot, SYSTEM, Windows PE, Windows setup or a task sequence. Host.Quiet says why.
        Quiet,
        // Update was pressed: the release is looked at again before anything is installed.
        Resolving
    }

    // What one check found, in the words of the chip. The adapter fills it from the tool's own update answer.
    public sealed class VersionCheck
    {
        public string Latest;
        public bool Newer;
        // Null when GitHub answered. Otherwise the reason, such as "GitHub could not be reached.".
        public string Error;
        // GitHub only asked the tool to wait (a limit): the chip shows it quietly, not as a failure.
        public bool Wait;
        public DateTime CheckedUtc;
    }

    // The colours as ARGB values, taken from the tool's theme by the adapter.
    public sealed class VersionCardColors
    {
        public int Back, Card, Line, Text, Text2, Accent, OnAccent, Hover, Ok, Warn, Err;
    }

    // What the chip and the bar need from the tool. Every member is called on the UI thread.
    public interface IVersionHost
    {
        // "TrackVice".
        string Product { get; }
        // "3.0.3".
        string Version { get; }
        // "23 November 2026", or empty.
        string BuildDate { get; }
        // True for the MSI install, false for an exe run from a folder.
        bool IsMsi { get; }
        VersionCardColors Colors { get; }
        // Why no check may run here at all, or null. Screenshot and demo runs, SYSTEM, Windows PE, setup, a task sequence.
        string Quiet { get; }
        // The policy DisableUpdateCheck: nothing is asked, the chip says the organization manages updates.
        bool PolicyOff { get; }
        // The policy DisableUpdateInstall (where the tool has it): checks run, Update is not offered.
        bool InstallOff { get; }
        // The setting Check for updates.
        bool CheckOn { get; }
        // The newest version whose bar the person closed with the X ("3.3.0"), or empty. Kept in the tool's settings.
        string DismissedVersion { get; set; }
        // Asks GitHub for the latest release. done may be called on any thread, once.
        void CheckNow(Action<VersionCheck> done);
        // Update was pressed for shown. The host looks at the release again (no cache), calls resolved with what it found
        // (or null when the look failed) on any thread, then installs or opens the release page as it does today.
        void Install(VersionCheck shown, Action<VersionCheck> resolved);
        // What's new: the release notes of the new version, or the changelog.
        void WhatsNew();
    }

    public enum VersionCardAction { None, Update, WhatsNew, CheckAgain, CheckNow, Dismiss }

    // The dot in the chip.
    public enum ChipDot
    {
        // No dot: the check is off, managed, or not made here.
        None,
        // Green: up to date.
        Ok,
        // Grey: the check could not be made.
        Grey,
        // Pulsing: a check or a second look is running.
        Checking,
        // The accent: a newer release is ready.
        News
    }

    // What the chip and the bar show now. Built by VersionCardModel.View, drawn by VersionChip and VersionBar.
    public sealed class VersionCardView
    {
        public VersionCardState State;
        // "Up to date, checked at 08:41".
        public string Status = "";
        // "Installed: 3.0.3 (MSI), 23 November 2026".
        public string Installed = "";
        // 0 quiet, 1 good, 2 news (accent), 3 warning.
        public int Tone;
        public bool Busy;

        // The chip: "3.0.3", the dot, and the full state line for the tooltip.
        public string ChipText = "";
        public ChipDot Dot;
        // True when a newer release is ready: the chip uses the accent.
        public bool ChipNews;
        public string ChipTip = "";
        // For screen readers: "TrackVice 3.0.3. Up to date, checked at 08:41".
        public string ChipName = "";

        // The bar: only when a newer release is ready and the person did not close the bar for it.
        public bool BarVisible;
        // "TrackVice 3.1.0 is ready".
        public string BarText = "";
        // From left to right: What's new, Update (not when the organization manages installs), Dismiss.
        public VersionCardAction[] BarActions = new VersionCardAction[0];

        public static string Label(VersionCardAction a)
        {
            switch (a)
            {
                case VersionCardAction.Update: return "Update";
                case VersionCardAction.WhatsNew: return "What's new";
                case VersionCardAction.CheckAgain: return "Check again";
                case VersionCardAction.CheckNow: return "Check now";
                case VersionCardAction.Dismiss: return "Not now";
                default: return "";
            }
        }
    }

    // The state of the chip and when it checks: at once when the window opens, then every 6 hours, one check at a time.
    public sealed class VersionCardModel
    {
        public static readonly TimeSpan Every = TimeSpan.FromHours(6);

        readonly IVersionHost host;
        // The clock. Replaced in the tests.
        public Func<DateTime> UtcNow = delegate { return DateTime.UtcNow; };
        // Runs a callback of the host on the UI thread. The driver sets it; the tests run it at once.
        public Action<Action> Post = delegate (Action a) { a(); };
        // Called on the UI thread when the chip or the bar must be drawn again.
        public event Action Changed;

        // True while the running check was asked for by the person (Check now, Check again); false for the automatic ones.
        public bool Manual;

        public VersionCardState State = VersionCardState.NotChecked;
        public VersionCheck Last;
        DateTime? started;
        bool inFlight;
        int generation;

        public VersionCardModel(IVersionHost host)
        {
            if (host == null) throw new ArgumentNullException("host");
            this.host = host;
        }

        public IVersionHost Host { get { return host; } }
        public bool InFlight { get { return inFlight; } }
        public DateTime? StartedUtc { get { return started; } }

        // The window was shown: check now, also when a check of an earlier start was recent.
        public bool Opened()
        {
            return Begin(false);
        }

        // The timer: a check when the last one started 6 hours ago or more.
        public bool Tick()
        {
            if (inFlight) return false;
            DateTime now = UtcNow();
            if (started.HasValue && now >= started.Value && now - started.Value < Every) return false;
            return Begin(false);
        }

        // Check now and Check again.
        public bool CheckNow()
        {
            return Begin(true);
        }

        // Says the state again without a check, for a setting or a policy that changed.
        public void Refresh()
        {
            if (inFlight) return;
            VersionCardState s = Gate(false);
            if (s == VersionCardState.Off && Last != null && Last.Error == null) State = Answer(Last);
            else if (s != VersionCardState.NotChecked) State = s;
            else if (State == VersionCardState.Quiet || State == VersionCardState.Managed || State == VersionCardState.Off) State = Last == null ? VersionCardState.NotChecked : Answer(Last);
            Raise();
        }

        // What stops a check now, or NotChecked when it may run.
        VersionCardState Gate(bool manual)
        {
            if (!string.IsNullOrEmpty(host.Quiet)) return VersionCardState.Quiet;
            if (host.PolicyOff) return VersionCardState.Managed;
            if (!manual && !host.CheckOn) return VersionCardState.Off;
            return VersionCardState.NotChecked;
        }

        bool Begin(bool manual)
        {
            if (inFlight) return false;
            VersionCardState g = Gate(manual);
            if (g != VersionCardState.NotChecked)
            {
                // With the setting turned off later, the answer of the last check stays.
                State = g == VersionCardState.Off && Last != null && Last.Error == null ? Answer(Last) : g;
                Raise();
                return false;
            }
            inFlight = true;
            Manual = manual;
            started = UtcNow();
            State = VersionCardState.Checking;
            int gen = ++generation;
            Raise();
            bool called = false;
            try
            {
                host.CheckNow(delegate (VersionCheck r)
                {
                    Post(delegate
                    {
                        if (called || gen != generation) return;
                        called = true;
                        Done(r);
                    });
                });
            }
            catch (Exception ex)
            {
                VersionCheck r = new VersionCheck();
                r.Error = ex.Message;
                if (!called) { called = true; Done(r); }
            }
            return true;
        }

        void Done(VersionCheck r)
        {
            inFlight = false;
            if (r == null) { r = new VersionCheck(); r.Error = "GitHub could not be reached."; }
            // A check that failed keeps the news of an earlier one: a newer version stays offered.
            if (r.Error != null && Last != null && Last.Error == null && Last.Newer)
            {
                State = VersionCardState.Available;
                Raise();
                return;
            }
            Last = r;
            State = Answer(r);
            Raise();
        }

        static VersionCardState Answer(VersionCheck r)
        {
            if (r.Error != null) return VersionCardState.Failed;
            return r.Newer ? VersionCardState.Available : VersionCardState.UpToDate;
        }

        // Update: only for a newer version, only when installs are allowed, and the release is looked at again first.
        public bool Install()
        {
            if (State != VersionCardState.Available || Last == null || host.InstallOff || inFlight) return false;
            if (!string.IsNullOrEmpty(host.Quiet) || host.PolicyOff) return false;
            VersionCheck shown = Last;
            inFlight = true;
            State = VersionCardState.Resolving;
            int gen = ++generation;
            Raise();
            bool called = false;
            Action<VersionCheck> resolved = delegate (VersionCheck r)
            {
                Post(delegate
                {
                    if (called || gen != generation) return;
                    called = true;
                    inFlight = false;
                    if (r != null && r.Error == null) { Last = r; State = Answer(r); }
                    else State = VersionCardState.Available;
                    Raise();
                });
            };
            try { host.Install(shown, resolved); }
            catch (Exception) { resolved(null); }
            return true;
        }

        // The host learned of a check it ran itself (Settings > Updates): the chip shows the same answer.
        public void Learned(VersionCheck r)
        {
            if (r == null || inFlight) return;
            if (r.Error != null && Last != null && Last.Error == null && Last.Newer) return;
            Last = r;
            State = Answer(r);
            Raise();
        }

        public void Press(VersionCardAction a)
        {
            switch (a)
            {
                case VersionCardAction.Update: Install(); break;
                case VersionCardAction.WhatsNew: host.WhatsNew(); break;
                case VersionCardAction.CheckAgain:
                case VersionCardAction.CheckNow: CheckNow(); break;
                case VersionCardAction.Dismiss: Dismiss(); break;
            }
        }

        // The X of the bar: the bar stays away until a version newer than this one is ready.
        public bool Dismiss()
        {
            if (Last == null || string.IsNullOrEmpty(Last.Latest) || (State != VersionCardState.Available && State != VersionCardState.Resolving)) return false;
            host.DismissedVersion = Last.Latest;
            Raise();
            return true;
        }

        // True when the bar of latest was closed: dismissed is the same version or a newer one. Numbers are compared part by
        // part (3.3.0 hides 3.3.0, not 3.3.1, and 3.10.0 is newer than 3.9.0); text that is no version hides only itself.
        public static bool IsDismissed(string dismissed, string latest)
        {
            if (string.IsNullOrEmpty(dismissed) || string.IsNullOrEmpty(latest)) return false;
            int c = CompareVersions(dismissed, latest);
            if (c == int.MinValue) return string.Equals(dismissed.Trim(), latest.Trim(), StringComparison.OrdinalIgnoreCase);
            return c >= 0;
        }

        // Negative when a is older than b, 0 when equal, positive when newer; int.MinValue when either is no version.
        public static int CompareVersions(string a, string b)
        {
            int[] x = Parts(a), y = Parts(b);
            if (x == null || y == null) return int.MinValue;
            for (int k = 0; k < Math.Max(x.Length, y.Length); k++)
            {
                int p = k < x.Length ? x[k] : 0, q = k < y.Length ? y[k] : 0;
                if (p != q) return p < q ? -1 : 1;
            }
            return 0;
        }

        static int[] Parts(string v)
        {
            if (v == null) return null;
            v = v.Trim();
            if (v.StartsWith("v", StringComparison.OrdinalIgnoreCase)) v = v.Substring(1);
            string[] t = v.Split('.');
            if (t.Length == 0 || t.Length > 4) return null;
            int[] r = new int[t.Length];
            for (int k = 0; k < t.Length; k++)
            {
                if (t[k].Length == 0 || t[k].Length > 6) return null;
                foreach (char ch in t[k]) if (ch < '0' || ch > '9') return null;
                r[k] = int.Parse(t[k], CultureInfo.InvariantCulture);
            }
            return r;
        }

        void Raise()
        {
            Action c = Changed;
            if (c != null) c();
        }

        public VersionCardView View()
        {
            return Describe(State, Last, host);
        }

        // "Installed: 3.0.3 (MSI), 23 November 2026".
        public static string InstalledText(string version, bool msi, string buildDate)
        {
            string s = "Installed: " + (version ?? "") + " (" + (msi ? "MSI" : "exe") + ")";
            if (!string.IsNullOrEmpty(buildDate)) s += ", " + buildDate;
            return s;
        }

        // "08:41" in local time.
        public static string ClockText(DateTime utc)
        {
            DateTime local = utc.Kind == DateTimeKind.Local ? utc : DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToLocalTime();
            return local.ToString("HH:mm", CultureInfo.InvariantCulture);
        }

        static string Plain(string s)
        {
            return (s ?? "").Trim().TrimEnd('.');
        }

        public static VersionCardView Describe(VersionCardState state, VersionCheck last, IVersionHost host)
        {
            VersionCardView v = new VersionCardView();
            v.State = state;
            v.Installed = InstalledText(host.Version, host.IsMsi, host.BuildDate);
            v.ChipText = host.Version ?? "";
            string tip = null;
            switch (state)
            {
                case VersionCardState.Checking:
                    v.Status = "Checking for updates\u2026";
                    v.Busy = true;
                    v.Dot = ChipDot.Checking;
                    break;
                case VersionCardState.Resolving:
                    v.Status = "Looking at " + (last != null ? last.Latest : "the release") + " again\u2026";
                    v.Busy = true;
                    v.Tone = 2;
                    v.Dot = ChipDot.Checking;
                    v.ChipNews = true;
                    break;
                case VersionCardState.UpToDate:
                    v.Status = "Up to date, checked at " + ClockText(last != null && last.CheckedUtc != default(DateTime) ? last.CheckedUtc : DateTime.UtcNow);
                    v.Tone = 1;
                    v.Dot = ChipDot.Ok;
                    break;
                case VersionCardState.Available:
                    v.Status = (last != null ? last.Latest : "A new version") + " is ready";
                    v.Tone = 2;
                    v.Dot = ChipDot.News;
                    v.ChipNews = true;
                    break;
                case VersionCardState.Failed:
                    string err = last != null ? Plain(last.Error) : "";
                    v.Status = err.Length == 0 ? "GitHub could not be reached" : err;
                    v.Tone = last != null && last.Wait ? 0 : 3;
                    v.Dot = ChipDot.Grey;
                    tip = v.Status + ".";
                    break;
                case VersionCardState.Off:
                    v.Status = "Update check is off";
                    break;
                case VersionCardState.Managed:
                    v.Status = "Updates are managed by your organization";
                    break;
                case VersionCardState.Quiet:
                    v.Status = Plain(host.Quiet).Length > 0 ? Plain(host.Quiet) : "No update check here";
                    break;
                default:
                    v.Status = "Not checked yet";
                    break;
            }
            v.ChipTip = tip ?? v.Status;
            v.ChipName = (host.Product ?? "") + " " + (host.Version ?? "") + ". " + v.ChipTip;

            bool ready = (state == VersionCardState.Available || state == VersionCardState.Resolving) && last != null && !string.IsNullOrEmpty(last.Latest);
            if (ready && !IsDismissed(host.DismissedVersion, last.Latest))
            {
                v.BarVisible = true;
                v.BarText = v.Busy ? v.Status : (host.Product ?? "") + " " + last.Latest + " is ready" + (host.InstallOff ? ". Your organization manages updates." : "");
                if (host.InstallOff) v.BarActions = new VersionCardAction[] { VersionCardAction.WhatsNew, VersionCardAction.Dismiss };
                else v.BarActions = new VersionCardAction[] { VersionCardAction.WhatsNew, VersionCardAction.Update, VersionCardAction.Dismiss };
            }
            return v;
        }
    }
}
