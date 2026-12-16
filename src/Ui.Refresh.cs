namespace TrackVice
{
    using System;
    using System.Windows.Forms;

    // A timer for one refreshed source in a window: it asks RefreshCadence how long to wait, stops while the window is
    // hidden or minimised, and reads at once when the window comes back after the wait has passed. It stops while a
    // read runs, so two reads of the same source never overlap: the owner calls Done when its read has finished.
    public sealed class RefreshTimer : IDisposable
    {
        static readonly Random Jitter = new Random();
        readonly Timer timer = new Timer();
        readonly Form form;
        readonly MethodInvoker read;
        public readonly RefreshCadence Cadence;
        // Whether something in what was last read is deploying: lists and Overview read faster then.
        public bool Deploying;
        DateTime lastReadUtc = DateTime.MinValue;
        TimeSpan? wait;
        bool running, started;

        public RefreshTimer(Form owner, RefreshKind kind, string source, MethodInvoker onRead)
        {
            form = owner;
            read = onRead;
            Cadence = new RefreshCadence(kind, source, RefreshModes.Current);
            timer.Tick += Safe.Wrap(delegate { timer.Stop(); Fire(); });
            form.Resize += Safe.Wrap(delegate { Wake(); });
            form.Activated += Safe.Wrap(delegate { Wake(); });
            form.VisibleChanged += Safe.Wrap(delegate { Wake(); });
            // Settings > Refresh, or its Reset: the wait in use is worked out again at once, not after it has run out.
            modeChanged = Safe.Wrap(delegate { ModeChanged(); });
            RefreshModes.Changed += modeChanged;
        }

        readonly EventHandler modeChanged;

        void ModeChanged()
        {
            if (form.IsDisposed) return;
            if (form.InvokeRequired) { try { form.BeginInvoke((MethodInvoker)ModeChanged); } catch (Exception) { } return; }
            if (started && !running) Schedule();
        }

        public static string SourceOf(IRemoteCatalog c)
        {
            if (c is SccmCatalog) return Modes.Sccm;
            if (c is AgentCatalog) return Modes.Agent;
            return Modes.Intune;
        }

        bool Shown
        {
            get { return form.Visible && form.WindowState != FormWindowState.Minimized; }
        }

        // The wait now in use, or null while paused.
        public TimeSpan? Wait
        {
            get { return wait; }
        }

        // For the status line: the wait without its jitter, and why it is longer than usual.
        public string Text
        {
            get
            {
                if (!wait.HasValue) return RefreshCadence.Every(null);
                TimeSpan? plain = Cadence.Next(DateTime.UtcNow, true, Deploying, null);
                return RefreshCadence.Every(plain) + (Cadence.Why != null ? ", " + Cadence.Why : "");
            }
        }

        // Starts reading on the cadence; the first read is the owner's own.
        public void Start()
        {
            started = true;
            Schedule();
        }

        public void Stop()
        {
            started = false;
            timer.Stop();
        }

        // A read starts now (the timer or F5): no timer read until Done.
        public void Reading()
        {
            running = true;
            timer.Stop();
        }

        // The read has finished: changed, or failed with err.
        public void Done(bool changed, Exception err)
        {
            running = false;
            DateTime now = DateTime.UtcNow;
            lastReadUtc = now;
            GraphException g = err as GraphException;
            if (g != null && g.RetryAfter.HasValue) Cadence.Throttled(g.RetryAfter, now);
            else if (err != null) Cadence.Failed(now);
            else Cadence.Read(changed, now);
            if (started) Schedule();
        }

        void Schedule()
        {
            timer.Stop();
            Cadence.Mode = RefreshModes.Current;
            wait = Cadence.Next(DateTime.UtcNow, Shown, Deploying, Jitter);
            if (!wait.HasValue || running || !started) return;
            timer.Interval = (int)Math.Max(1000, Math.Min(int.MaxValue, wait.Value.TotalMilliseconds));
            timer.Start();
        }

        // The window is shown again: read at once when the wait has passed, else wait the rest.
        void Wake()
        {
            if (!started || running || !Shown) { if (!Shown) { timer.Stop(); wait = null; } return; }
            if (timer.Enabled) return;
            TimeSpan? next = Cadence.Next(DateTime.UtcNow, true, Deploying, null);
            if (next.HasValue && DateTime.UtcNow - lastReadUtc >= next.Value) Fire();
            else Schedule();
        }

        void Fire()
        {
            if (running || !started) return;
            if (!Shown) { wait = null; return; }
            read();
        }

        public void Dispose()
        {
            RefreshModes.Changed -= modeChanged;
            timer.Stop();
            timer.Dispose();
        }
    }

    public sealed partial class MainForm
    {
        // How often the watched remote device is read: from what each read found. Null for this device and the demo.
        RefreshCadence watchCadence;
        static readonly Random WatchJitter = new Random();
        DateTime watchReadUtc = DateTime.MinValue;

        void NewWatchCadence(Engine e)
        {
            watchCadence = e != null && e.IsRemote ? new RefreshCadence(RefreshKind.Watch, e.Mode, RefreshModes.Current) : null;
        }

        bool WindowShown
        {
            get { return Visible && WindowState != FormWindowState.Minimized; }
        }

        const string RotationProblemKey = "rotation";

        // A read of an agent device that Azure refused (403, AuthenticationFailed): its link's policy may be gone after new
        // links on another PC. Null after a good read, which takes the line away again.
        static string RotationLine(Exception err)
        {
            if (err == null) return null;
            string customer = null;
            try { Customer c = CustomerUi.Book.Current; customer = c != null ? c.Name : null; }
            catch (Exception) { customer = null; }
            string line = LinkRotation.ForFailure(err.Message, YourStorageUi.Demo ? null : YourStorageUi.Secrets, customer);
            return line != null ? line + " " + LinkRotation.GetNewLinksTodo : null;
        }

        // After a read of the watched remote device: the next read is sooner while it changes and later while it is quiet.
        void AfterWatchRead(Engine e, Batch b, Exception err)
        {
            watchReadUtc = DateTime.UtcNow;
            if (e == engine) NoteWatchRead(e, err);
            if (e == engine && e != null && e.Mode == Modes.Agent) ProblemStatus(RotationProblemKey, RotationLine(err));
            if (watchCadence == null || e != engine) return;
            GraphException g = err as GraphException;
            DateTime now = DateTime.UtcNow;
            if (g != null && g.RetryAfter.HasValue) watchCadence.Throttled(g.RetryAfter, now);
            else if (err != null) watchCadence.Failed(now);
            else watchCadence.Read(b, now);
            watchCadence.Mode = RefreshModes.Current;
            pollTimer.Interval = WatchIntervalMs;
        }

        // The wait between reads of what is watched: the cadence for a remote device, the engine's own for this device
        // and the demo. The poll timer is the only timer that reads the watched device; this sets its interval.
        int WatchIntervalMs
        {
            get
            {
                if (engine == null) return 2000;
                if (watchCadence == null) return engine.PollIntervalMs;
                watchCadence.Mode = RefreshModes.Current;
                TimeSpan? next = watchCadence.Next(DateTime.UtcNow, true, false, WatchJitter);
                return next.HasValue ? (int)Math.Max(1000, Math.Min(int.MaxValue, next.Value.TotalMilliseconds)) : engine.PollIntervalMs;
            }
        }

        // A remote device is not read while the window is minimised or hidden; this device and the demo are.
        bool WatchPaused
        {
            get { return watchCadence != null && !WindowShown; }
        }

        // The status bar: how often the watched remote device is read now.
        string WatchEvery
        {
            get
            {
                if (watchCadence == null || engine == null) return null;
                if (!WindowShown) return "paused while minimised";
                string s = RefreshCadence.Every(watchCadence.Next(DateTime.UtcNow, true, false, null));
                return watchCadence.Why != null ? s + ", " + watchCadence.Why : s;
            }
        }

        // Overview: faster while a device deploys, slower when idle, not at all while minimised.
        readonly RefreshCadence overviewCadence = new RefreshCadence(RefreshKind.Overview, Modes.Agent, RefreshMode.Automatic);
        bool overviewDeploying;

        TimeSpan OverviewWait
        {
            get
            {
                overviewCadence.Mode = RefreshModes.Current;
                return overviewCadence.Next(DateTime.UtcNow, true, overviewDeploying, null) ?? TimeSpan.FromMinutes(1);
            }
        }

        // Overview is read again when it is shown and older than this.
        TimeSpan OverviewStale
        {
            get { TimeSpan w = OverviewWait; return w > TimeSpan.FromSeconds(10) ? w - TimeSpan.FromSeconds(10) : w; }
        }

        int OverviewListSeconds
        {
            get { return (int)OverviewWait.TotalSeconds; }
        }

        string OverviewEvery
        {
            get { return WindowShown ? "read " + RefreshCadence.Every(OverviewWait) : "paused while minimised"; }
        }

        void AfterOverviewRead(OverviewSnapshot snap)
        {
            bool any = false;
            if (snap != null) foreach (OverviewDevice o in snap.Devices) if (o.D != null && States.IsActive(o.D.State)) { any = true; break; }
            overviewDeploying = any;
            overviewCadence.Read(any, DateTime.UtcNow);
            if (snap != null && ((snap.Problems.Count > 0 && snap.Devices.Count == 0) || snap.Offline.Count > 0)) overviewCadence.Failed(DateTime.UtcNow);
            UpdateOfflineBar();
            if (overviewTimer != null) overviewTimer.Interval = (int)Math.Max(5000, OverviewWait.TotalMilliseconds);
        }

        // Coming back to the window reads the watched remote device at once when its wait has passed.
        void HookRefresh()
        {
            RefreshModes.Current = ReadRefreshMode();
            // A new Refresh mode (Settings or its Reset) sets the watched device's and Overview's waits at once.
            EventHandler mode = Safe.Wrap(delegate
            {
                if (IsDisposed) return;
                if (InvokeRequired) { try { BeginInvoke((MethodInvoker)delegate { Safe.Run(RefreshModeChanged); }); } catch (Exception) { } return; }
                RefreshModeChanged();
            });
            RefreshModes.Changed += mode;
            FormClosed += delegate { RefreshModes.Changed -= mode; };
            EventHandler wake = Safe.Wrap(delegate
            {
                if (watchCadence == null || !watching || busy || !WindowShown) return;
                if (DateTime.UtcNow - watchReadUtc >= TimeSpan.FromMilliseconds(pollTimer.Interval)) Poll();
                UpdateStatusRight();
            });
            Activated += wake;
            Resize += wake;
            EventHandler home = Safe.Wrap(delegate
            {
                // Classic Overview, or a page of the new layout that shows the Overview read.
                if (!(OverviewVisible || SnapshotPageVisible) || !WindowShown || overviewDemo || overviewLoading) return;
                if (DateTime.UtcNow - overviewReadUtc > OverviewStale) RefreshOverview(false);
            });
            Activated += home;
            Resize += home;
        }

        void RefreshModeChanged()
        {
            if (watching && engine != null) pollTimer.Interval = WatchIntervalMs;
            if (overviewTimer != null) overviewTimer.Interval = (int)Math.Max(5000, OverviewWait.TotalMilliseconds);
            UpdateStatusRight();
        }

        public static RefreshMode ReadRefreshMode()
        {
            bool byPolicy;
            using (LiveRegistry reg = new LiveRegistry())
                return RefreshModes.Effective(reg, Prefs.Get(RefreshModes.PrefName, null), out byPolicy);
        }

        public static bool RefreshByPolicy()
        {
            bool byPolicy;
            using (LiveRegistry reg = new LiveRegistry())
                RefreshModes.Effective(reg, null, out byPolicy);
            return byPolicy;
        }
    }
}
