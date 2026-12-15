namespace TrackVice
{
    using System;
    using System.Drawing;
    using System.Windows.Forms;

    // The line that says the connection is lost and what is shown instead: the text and a Retry button.
    public sealed class OfflineBar : FlatControl
    {
        readonly FlatButton retry = new FlatButton(OfflineText.Retry, "");
        string text = "";
        public event EventHandler RetryClicked;

        public OfflineBar()
        {
            Dock = DockStyle.Top;
            Height = Dpi.S(36);
            Visible = false;
            AccessibleName = "Connection";
            AccessibleRole = AccessibleRole.StaticText;
            retry.Compact = true;
            retry.AutoWidth();
            retry.Click += delegate
            {
                EventHandler h = RetryClicked;
                if (h != null) h(this, EventArgs.Empty);
            };
            Controls.Add(retry);
            LayoutRetry();
        }

        public string Line
        {
            get { return text; }
            set
            {
                string t = value ?? "";
                if (t == text) return;
                text = t;
                AccessibleName = text.Length > 0 ? text : "Connection";
                Invalidate();
                // Announced to screen readers when the line appears or changes.
                if (text.Length > 0 && IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.NameChange, -1);
            }
        }

        public bool Trying
        {
            set
            {
                retry.Text = value ? OfflineText.Trying : OfflineText.Retry;
                retry.Enabled = !value;
                retry.AutoWidth();
                LayoutRetry();
            }
        }

        void LayoutRetry()
        {
            retry.Location = new Point(Math.Max(0, Width - retry.Width - Dpi.S(12)), (Height - retry.Height) / 2);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutRetry();
        }

        public override void ApplyTheme(Theme t)
        {
            base.ApplyTheme(t);
            retry.ApplyTheme(t);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(T.WarnBg);
            Rectangle r = new Rectangle(Dpi.S(16), 0, Math.Max(0, retry.Left - Dpi.S(24)), Height);
            TextRenderer.DrawText(e.Graphics, text, Fonts.Ui, r, T.WarnFg,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }
    }

    // Keeps an OfflineBar in step with a ReadStatus: shows the line while it is offline, "Trying again…" while it reads,
    // and reads again on its own when the network is back (at most once per key in 10 s). One per window. Dispose it
    // with the window: it holds events of the status and of NetworkWatch.Shared.
    public sealed class OfflineBinding : IDisposable
    {
        static readonly RetryGate Gate = new RetryGate(TimeSpan.FromSeconds(10));
        readonly Control owner;
        readonly OfflineBar bar;
        readonly Action retry;
        readonly string key;
        ReadStatus status;
        bool disposed;
        // Set for a screenshot: this status is shown as it is, at this time.
        public Func<DateTime> Now = delegate { return DateTime.UtcNow; };

        public OfflineBinding(Control owner, OfflineBar bar, string key, Action retry)
        {
            this.owner = owner;
            this.bar = bar;
            this.key = key;
            this.retry = retry;
            bar.RetryClicked += Clicked;
            if (NetworkWatch.Shared != null) NetworkWatch.Shared.Back += Back;
        }

        public ReadStatus Status
        {
            get { return status; }
        }

        // Follows another status (null: none, the bar hides).
        public void Follow(ReadStatus s)
        {
            if (ReferenceEquals(s, status)) { Refresh(); return; }
            if (status != null) status.Changed -= Changed;
            status = s;
            if (status != null) status.Changed += Changed;
            Refresh();
        }

        void Changed(object sender, EventArgs e)
        {
            if (disposed || owner.IsDisposed) return;
            if (owner.InvokeRequired)
            {
                try { owner.BeginInvoke((MethodInvoker)delegate { Safe.Run(Refresh); }); } catch (Exception) { }
                return;
            }
            Refresh();
        }

        public void Refresh()
        {
            if (disposed || owner.IsDisposed) return;
            ReadStatus s = status;
            string line = OfflineText.Line(s, Now(), TimeZoneInfo.Local);
            bar.Trying = s != null && s.Reading;
            bar.Line = line ?? "";
            bool show = line != null;
            if (bar.Visible != show) bar.Visible = show;
        }

        void Clicked(object sender, EventArgs e)
        {
            Safe.Run(delegate
            {
                retry();
                Refresh();
            });
        }

        // The network is back (a pool thread): read again once, when this place is offline.
        void Back(object sender, EventArgs e)
        {
            if (disposed || owner.IsDisposed) return;
            try
            {
                owner.BeginInvoke((MethodInvoker)delegate
                {
                    Safe.Run(delegate
                    {
                        ReadStatus s = status;
                        if (disposed || s == null || !s.Offline || s.Reading) return;
                        if (!Gate.Allow(key, DateTime.UtcNow)) return;
                        retry();
                    });
                });
            }
            catch (Exception) { }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            bar.RetryClicked -= Clicked;
            if (NetworkWatch.Shared != null) NetworkWatch.Shared.Back -= Back;
            if (status != null) status.Changed -= Changed;
            status = null;
        }
    }

    public sealed partial class MainForm
    {
        OfflineBar offlineBar;
        OfflineBinding offlineBinding;
        // The status of reading the watched remote device. A new one for each device watched.
        ReadStatus watchStatus = new ReadStatus("");
        Engine watchStatusFor;
        System.Windows.Forms.Timer offlineTick;
        // Set by the shell for the new layout: whether it is on, the status of the page shown, and its own Retry
        // (true when it read). Classic never sets them.
        internal Func<bool> shellLayoutOn;
        internal Func<ReadStatus> shellConnection;
        internal Func<bool> shellRetry;

        // One bar for the whole window, above the page (and above chips when the device view shows). Hidden unless offline.
        void WireOffline()
        {
            offlineBar = new OfflineBar();
            Controls.Add(offlineBar);
            themed.Add(offlineBar);
            Controls.SetChildIndex(offlineBar, Controls.GetChildIndex(chips) + 1);
            if (NetworkWatch.Shared == null && start.Shot == null)
                NetworkWatch.Shared = new NetworkWatch(NetworkWatch.System(), TimeSpan.FromSeconds(2));
            offlineBinding = new OfflineBinding(this, offlineBar, "window", delegate { RetryAll(); });
            // Which place the bar follows changes with the page shown; a light check each second keeps it right
            // without the page code having to tell. The shell may also call UpdateOfflineBar.
            offlineTick = new System.Windows.Forms.Timer();
            offlineTick.Interval = 1000;
            offlineTick.Tick += Safe.Wrap(delegate { UpdateOfflineBar(); });
            offlineTick.Start();
            FormClosed += delegate
            {
                offlineTick.Stop();
                offlineBinding.Dispose();
                NetworkWatch w = NetworkWatch.Shared;
                NetworkWatch.Shared = null;
                if (w != null) w.Dispose();
            };
            UpdateOfflineBar();
        }

        // The status of the place shown now, or null.
        ReadStatus ShownConnection()
        {
            if (start != null && start.Shot != null && start.Offline) return ShotOffline();
            if (shellLayoutOn != null && shellLayoutOn()) return shellConnection != null ? shellConnection() : null;
            if (OverviewVisible) return overviewLoader != null && !overviewDemo ? overviewLoader.All : null;
            if (ListVisible) return null;
            return engine != null && engine.IsRemote && !demoOpen ? watchStatus : null;
        }

        ReadStatus shotStatus;

        // --offline in a screenshot: a lost connection after a read at 10:42.
        ReadStatus ShotOffline()
        {
            if (shotStatus == null)
            {
                shotStatus = new ReadStatus("");
                DateTime t = DateTime.Today.AddHours(10).AddMinutes(42).ToUniversalTime();
                shotStatus.Good(t);
                shotStatus.Failed(new System.Net.Sockets.SocketException(), t.AddMinutes(1));
            }
            return shotStatus;
        }

        void UpdateOfflineBar()
        {
            if (offlineBinding == null || IsDisposed) return;
            ReadStatus s = ShownConnection();
            offlineBinding.Follow(s);
            if (compact != null && !compact.IsDisposed) compact.ShowConnection(engine != null && engine.IsRemote ? watchStatus : null, delegate { RetryAll(); });
        }

        // Retry, or the network is back: reads again what is shown offline. The binding has already checked the 10 s gate
        // for the automatic one.
        void RetryAll()
        {
            if (IsDisposed) return;
            if (shellLayoutOn != null && shellLayoutOn())
            {
                if (shellRetry != null) shellRetry();
                return;
            }
            if (engine != null && engine.IsRemote && !demoOpen && watchStatus.Offline && !busy)
            {
                watchStatus.Begin();
                RunPoll(engine, false);
            }
            if (overviewLoader != null && !overviewDemo && overviewPage != null && overviewLoader.All.Offline && !overviewLoading)
                RefreshOverview(true);
        }

        // After a read of the watched remote device (Ui.Refresh.cs): good, or failed with err.
        void NoteWatchRead(Engine e, Exception err)
        {
            if (e == null || !e.IsRemote) return;
            if (!ReferenceEquals(watchStatusFor, e))
            {
                watchStatus = new ReadStatus("");
                watchStatusFor = e;
            }
            DateTime now = DateTime.UtcNow;
            if (err == null) watchStatus.Good(now); else watchStatus.Failed(err, now);
            UpdateOfflineBar();
        }
    }
}
