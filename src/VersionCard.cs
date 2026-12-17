// The version card of the Vice tools: the installed version and the answer of the update check, on the Start page.
// This file is the same in every Vice tool. Change it in one, copy it to all, and update the hash in
// tests/VersionCardTests.cs (sha256sum src/VersionCard.cs src/Ui.VersionCard.cs). What differs per tool is in its
// own adapter file (VersionHost.cs or Ui.VersionHost.cs). No WinForms here, so the tests of every tool can build it.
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

    // What one check found, in the words of the card. The adapter fills it from the tool's own update answer.
    public sealed class VersionCheck
    {
        public string Latest;
        public bool Newer;
        // Null when GitHub answered. Otherwise the reason, such as "GitHub could not be reached.".
        public string Error;
        public DateTime CheckedUtc;
    }

    // The colours of the card as ARGB values, taken from the tool's theme by the adapter.
    public sealed class VersionCardColors
    {
        public int Back, Card, Line, Text, Text2, Accent, OnAccent, Hover, Ok, Warn, Err;
    }

    // What the card needs from the tool. Every member is called on the UI thread.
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
        // The policy DisableUpdateCheck: nothing is asked, the card says the organization manages updates.
        bool PolicyOff { get; }
        // The policy DisableUpdateInstall (where the tool has it): checks run, Update is not offered.
        bool InstallOff { get; }
        // The setting Check for updates.
        bool CheckOn { get; }
        // Asks GitHub for the latest release. done may be called on any thread, once.
        void CheckNow(Action<VersionCheck> done);
        // Update was pressed for shown. The host looks at the release again (no cache), calls resolved with what it found
        // (or null when the look failed) on any thread, then installs or opens the release page as it does today.
        void Install(VersionCheck shown, Action<VersionCheck> resolved);
        // What's new: the release notes of the new version, or the changelog.
        void WhatsNew();
    }

    public enum VersionCardAction { None, Update, WhatsNew, CheckAgain, CheckNow }

    // What the card shows now. Built by VersionCardModel.View, drawn by VersionCard.
    public sealed class VersionCardView
    {
        public VersionCardState State;
        // "Up to date, checked at 08:41".
        public string Status = "";
        // "Installed: 3.0.3 (MSI), 23 November 2026".
        public string Installed = "";
        // A second line under the status, or empty: why a check could not run, or that updates are managed.
        public string Detail = "";
        // 0 quiet, 1 good, 2 news (accent), 3 warning.
        public int Tone;
        // The buttons from left to right. CheckNow is always the last one.
        public VersionCardAction[] Actions = new VersionCardAction[0];
        public bool CheckNowEnabled;
        public bool Busy;

        public static string Label(VersionCardAction a)
        {
            switch (a)
            {
                case VersionCardAction.Update: return "Update";
                case VersionCardAction.WhatsNew: return "What's new";
                case VersionCardAction.CheckAgain: return "Check again";
                case VersionCardAction.CheckNow: return "Check now";
                default: return "";
            }
        }

        // For screen readers: the whole card as one sentence.
        public string Spoken
        {
            get { return Status + ". " + Installed + "." + (Detail.Length > 0 ? " " + Detail : ""); }
        }
    }

    // The state of the card and when it checks: at once when the window opens, then every 6 hours, one check at a time.
    public sealed class VersionCardModel
    {
        public static readonly TimeSpan Every = TimeSpan.FromHours(6);

        readonly IVersionHost host;
        // The clock. Replaced in the tests.
        public Func<DateTime> UtcNow = delegate { return DateTime.UtcNow; };
        // Runs a callback of the host on the UI thread. The card sets it; the tests run it at once.
        public Action<Action> Post = delegate (Action a) { a(); };
        // Called on the UI thread when the card must be drawn again.
        public event Action Changed;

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
                // With the setting turned off later, the answer of the last check stays on the card.
                State = g == VersionCardState.Off && Last != null && Last.Error == null ? Answer(Last) : g;
                Raise();
                return false;
            }
            inFlight = true;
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

        // The host learned of a check it ran itself (Settings > Updates): the card shows the same answer.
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
            }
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
            v.CheckNowEnabled = state != VersionCardState.Managed && state != VersionCardState.Quiet && state != VersionCardState.Checking && state != VersionCardState.Resolving;
            switch (state)
            {
                case VersionCardState.Checking:
                    v.Status = "Checking for updates\u2026";
                    v.Busy = true;
                    break;
                case VersionCardState.Resolving:
                    v.Status = "Looking at " + (last != null ? last.Latest : "the release") + " again\u2026";
                    v.Busy = true;
                    v.Tone = 2;
                    break;
                case VersionCardState.UpToDate:
                    v.Status = "Up to date, checked at " + ClockText(last != null && last.CheckedUtc != default(DateTime) ? last.CheckedUtc : DateTime.UtcNow);
                    v.Tone = 1;
                    break;
                case VersionCardState.Available:
                    v.Status = (last != null ? last.Latest : "A new version") + " is ready";
                    v.Tone = 2;
                    if (host.InstallOff)
                    {
                        v.Detail = "Updates are managed by your organization.";
                        v.Actions = new VersionCardAction[] { VersionCardAction.WhatsNew, VersionCardAction.CheckNow };
                    }
                    else v.Actions = new VersionCardAction[] { VersionCardAction.Update, VersionCardAction.WhatsNew, VersionCardAction.CheckNow };
                    return v;
                case VersionCardState.Failed:
                    string err = last != null ? Plain(last.Error) : "";
                    v.Status = err.Length == 0 || err.IndexOf("reached", StringComparison.OrdinalIgnoreCase) >= 0 ? "GitHub could not be reached" : err;
                    v.Tone = 3;
                    v.Actions = new VersionCardAction[] { VersionCardAction.CheckAgain };
                    return v;
                case VersionCardState.Off:
                    v.Status = "Update check is off";
                    v.Detail = "Turn on Check for updates in Settings, or press Check now.";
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
            v.Actions = new VersionCardAction[] { VersionCardAction.CheckNow };
            return v;
        }
    }
}
