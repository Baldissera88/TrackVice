namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Drawing;
    using System.Globalization;
    using System.Text;
    using System.Threading;
    using System.Windows.Forms;

    // The update settings in the user's TrackVice settings.
    public sealed class PrefsUpdateStore : IUpdatePrefs
    {
        public string Get(string name)
        {
            return Prefs.Get(name, null);
        }

        public void Set(string name, string value)
        {
            Prefs.Set(name, value);
        }
    }

    // Settings > Updates, the helper window and the start of the helper.
    public static class UpdatesUi
    {
        // The last answer from GitHub in this run, for Settings.
        public static AppUpdateInfo Last;
        // Set by the main window: asks and installs.
        public static Action<AppUpdateInfo> Install;
        // Screenshots show this instead of asking GitHub.
        public static AppUpdateInfo Demo;
        // Set by the main window: the answer of Check now here, and a change of the setting, for the version card.
        public static Action<AppUpdateInfo> Checked;
        public static Action SettingChanged;
        static bool wired;

        public static void Wire()
        {
            if (wired) return;
            wired = true;
            AppUpdate.Prefs = new PrefsUpdateStore();
        }

        public static AppUpdateInfo DemoInfo()
        {
            AppUpdateInfo r = new AppUpdateInfo();
            r.Latest = "1.3.0";
            r.Newer = true;
            r.Url = AppUpdate.ReleasesUrl + "/tag/v1.3.0";
            r.MsiUrl = AppUpdate.ReleasesUrl + "/download/v1.3.0/TrackVice.msi";
            r.ExeUrl = AppUpdate.ReleasesUrl + "/download/v1.3.0/TrackVice.exe";
            r.SumsUrl = AppUpdate.ReleasesUrl + "/download/v1.3.0/SHA256SUMS.txt";
            r.CheckedUtc = DateTime.UtcNow.AddMinutes(-3);
            r.Notes = "17 November 2026.\n\n• TrackVice updates itself from its GitHub releases, as LogVice does. Settings > Updates turns it off.\n• Each SCCM task sequence run is its own row.";
            return r;
        }

        // The reason of a failed check, the rest of the line, and under it the exact status for a ticket.
        public static string FailedText(AppUpdateInfo r, string rest)
        {
            string s = r.Error + rest;
            if (!string.IsNullOrEmpty(r.Detail)) s += "\r\nDetails: " + r.Detail;
            return s;
        }

        // " Last tried 10:05." after a check that failed, with the day when it was not today. Empty when the last try worked.
        public static string TriedText(AppUpdateInfo r)
        {
            DateTime? t = null;
            if (r != null) { if (r.Error != null && r.TriedUtc != default(DateTime)) t = r.TriedUtc; }
            else if (Demo == null) t = AppUpdate.LastFailedTry;
            if (!t.HasValue) return "";
            DateTime local = DateTime.SpecifyKind(t.Value, DateTimeKind.Utc).ToLocalTime();
            return " Last tried " + (local.Date == DateTime.Now.Date ? local.ToString("HH:mm", CultureInfo.InvariantCulture) : local.ToString("d MMMM HH:mm", CultureInfo.CurrentCulture)) + ".";
        }

        // The made-up answer of a picture: a failed check in the state that --update names, with the last good check the day before.
        public static AppUpdateInfo DemoFailed(string state)
        {
            AppUpdateInfo r = new AppUpdateInfo();
            DateTime day = DateTime.Now.Date;
            r.CheckedUtc = day.AddDays(-1).AddHours(8).AddMinutes(41).ToUniversalTime();
            r.TriedUtc = day.AddHours(10).AddMinutes(5).ToUniversalTime();
            if (state == "waiting")
            {
                r.Wait = true;
                r.RetryUtc = day.AddHours(10).AddMinutes(42).ToUniversalTime();
                r.Error = UpdateReasons.WaitText(r.RetryUtc);
                r.Detail = "ProtocolError 403 rate limit";
            }
            else
            {
                r.Error = UpdateReasons.NotTrusted;
                r.Detail = "TrustFailure";
            }
            return r;
        }

        static string WhenText(DateTime utc)
        {
            return utc.ToLocalTime().ToString("d MMMM yyyy HH:mm", CultureInfo.CurrentCulture);
        }

        public static void OpenReleasePage()
        {
            try { LaunchGuard.OpenWeb(AppUpdate.ReleasesUrl); } catch (Exception) { }
        }

        // Release page and What's new, the two rows after the update rows.
        public static List<Control> LinkRows(Theme theme)
        {
            List<Control> l = new List<Control>();
            FlatButton bOpen = new FlatButton("Open", null);
            bOpen.Compact = true;
            bOpen.AutoWidth();
            bOpen.Width += Dpi.S(8);
            bOpen.ApplyTheme(theme);
            bOpen.Click += Safe.Wrap(delegate { OpenReleasePage(); });
            SettingRow release = new SettingRow(Glyphs.Info, "Release page", AppUpdate.ReleasesUrl, bOpen);
            release.MonoDesc = true;
            l.Add(release);
            FlatButton bShow = new FlatButton("Show", null);
            bShow.Compact = true;
            bShow.AutoWidth();
            bShow.Width += Dpi.S(8);
            bShow.ApplyTheme(theme);
            SettingRow news = new SettingRow(Glyphs.Info, "What's new", "Read what changed in this version and the ones before it.", bShow);
            bShow.Click += Safe.Wrap(delegate
            {
                using (WhatsNewDialog d = new WhatsNewDialog(theme)) d.ShowDialog(news.FindForm());
            });
            l.Add(news);
            return l;
        }

        public static List<Control> SettingRows(Theme theme, MethodInvoker relayout)
        {
            Wire();
            List<Control> l = new List<Control>();
            string blocked = Demo != null ? null : AppUpdate.Blocked;
            bool policy = Demo == null && blocked != null && blocked.IndexOf(UpdateGate.PolicyValue, StringComparison.Ordinal) >= 0;
            if (policy)
            {
                SettingRow pol = new SettingRow(Glyphs2.Sync, "Check for updates", blocked, null);
                pol.Value = "Off";
                l.Add(pol);
            }
            else
            {
                Toggle tog = new Toggle();
                tog.On = AppUpdate.Enabled;
                tog.Changed += Safe.Wrap(delegate
                {
                    if (Demo != null) return;
                    AppUpdate.Enabled = tog.On;
                    if (SettingChanged != null) SettingChanged();
                });
                l.Add(new SettingRow(Glyphs2.Sync, "Check for updates", "At every start and every 6 hours while it is open, TrackVice asks GitHub which version is the latest. The chip after the title of Overview shows the answer, and the status bar says so when there is a newer one. Nothing about you or your devices is sent. Never on the command line, as the agent, in Windows PE, during Windows setup or the ESP, or as SYSTEM. Administrators can turn it off for everyone with the DWORD DisableUpdateCheck = 1 under HKLM\\SOFTWARE\\Policies\\TrackVice.", tog));
            }

            // What is installed: the version, how it was installed and when it was built. The chip on Overview opens here.
            bool msi = Demo != null ? true : AppUpdate.IsInstalled;
            l.Add(new SettingRow(Glyphs.Info, "Version", Vice.Shared.VersionCardModel.InstalledText(Program.Version, msi, Program.BuildDate), null));

            FlatButton b = new FlatButton("Check now", null);
            b.Compact = true;
            SettingRow row = new SettingRow(Glyphs.Info, "Updates", "", b);
            AppUpdateInfo shown = Demo ?? Last;
            MethodInvoker show = null;
            show = delegate
            {
                AppUpdateInfo r = shown;
                string desc, text;
                DateTime? last = Demo != null ? (DateTime?)Demo.CheckedUtc : AppUpdate.LastChecked;
                string when = last.HasValue ? " Last checked " + WhenText(last.Value) + "." : " Not checked yet.";
                if (blocked != null && !policy) { desc = blocked + " Releases are published on " + AppUpdate.ReleasesUrl + "."; text = "Check now"; }
                else if (policy) { desc = "Releases are published on " + AppUpdate.ReleasesUrl + "."; text = "Check now"; }
                else if (r == null) { desc = "You have TrackVice " + Program.Version + "." + when + TriedText(null) + " Releases are published on " + AppUpdate.ReleasesUrl + "."; text = "Check now"; }
                else if (r.Error != null) { desc = FailedText(r, when + TriedText(r) + " Releases are published on " + AppUpdate.ReleasesUrl + "."); text = "Check now"; }
                else if (r.Newer)
                {
                    bool can = Demo != null || r.CanInstall;
                    desc = "TrackVice " + r.Latest + " is out. You have " + Program.Version + "." + when + " " + (can ? "Install downloads it from GitHub, checks it against the release's " + (ReleaseSignature.Configured ? "signature and checksum" : "checksum") + " and installs it. TrackVice then opens again." : "Download opens the release page.");
                    text = (can ? "Install " : "Download ") + r.Latest;
                }
                else { desc = "You have the latest version, " + Program.Version + "." + when; text = "Check now"; }
                row.Desc = desc;
                b.Text = text;
                b.AutoWidth();
                b.Width += Dpi.S(8);
                b.Enabled = blocked == null;
                row.PerformLayout();
                row.Invalidate();
                if (relayout != null) relayout();
            };
            b.Click += Safe.Wrap(delegate
            {
                AppUpdateInfo r = shown;
                if (Demo != null) return;
                if (r != null && r.Newer)
                {
                    if (Install != null)
                    {
                        Form f = row.FindForm();
                        AppUpdateInfo go = r;
                        if (f != null && f.Modal)
                        {
                            f.FormClosed += delegate { Install(go); };
                            f.Close();
                        }
                        else Install(go);
                    }
                    else try { LaunchGuard.OpenWeb(LaunchGuard.WebLinkOr(r.Url, AppUpdate.ReleasesUrl)); } catch (Exception) { }
                    return;
                }
                blocked = AppUpdate.Blocked;
                if (blocked != null) { show(); return; }
                b.Enabled = false;
                row.Desc = "Checking GitHub…";
                row.Invalidate();
                AppUpdate.CheckAsync(delegate (AppUpdateInfo res)
                {
                    try
                    {
                        if (row.IsDisposed || !row.IsHandleCreated) return;
                        row.BeginInvoke((MethodInvoker)delegate
                        {
                            shown = res;
                            if (res.Error == null) Last = res;
                            show();
                            if (Checked != null) Checked(res);
                        });
                    }
                    catch (InvalidOperationException) { }
                }, true);
            });
            b.ApplyTheme(theme);
            show();
            l.Add(row);
            return l;
        }

        // The helper started with --apply-update, from a copy of TrackVice.exe in the work folder.
        public static int Apply(string[] args)
        {
            if (args.Length < 5) return 2;
            UpdateJob job = new UpdateJob(args);
            try { Application.EnableVisualStyles(); } catch (InvalidOperationException) { }
            try
            {
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) Dpi.Scale = Math.Max(1f, g.DpiX / 96f);
            }
            catch (Exception) { }
            Fonts.Init();
            using (UpdaterForm f = new UpdaterForm(job.Version, Theme.Named(Theme.SavedName())))
            {
                f.Shown += delegate { ThreadPool.QueueUserWorkItem(delegate { job.Run(f); }); };
                Application.Run(f);
            }
            return job.Result;
        }
    }

    // In the status bar: a newer TrackVice is out. Installs only when clicked.
    public sealed class UpdateNote : FlatControl
    {
        const string Action = "Install";
        public event EventHandler InstallClicked;
        bool working;

        public UpdateNote()
        {
            Cursor = Cursors.Hand;
            TabStop = false;
        }

        public void Say(string text, bool action)
        {
            Text = text;
            working = !action;
            Cursor = action ? Cursors.Hand : Cursors.Default;
            Fit();
            Invalidate();
        }

        void Fit()
        {
            int w = TextRenderer.MeasureText(Text, Fonts.Ui).Width + Dpi.S(8);
            if (!working) w += TextRenderer.MeasureText(Action, Fonts.UiSemibold).Width + Dpi.S(4);
            Width = w + Dpi.S(20);
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (!working && InstallClicked != null) InstallClicked(this, e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Bg);
            int tw = TextRenderer.MeasureText(Text, Fonts.Ui).Width;
            int x = Dpi.S(16);
            Draw.Text(g, Text, Fonts.Ui, new Rectangle(x, 0, tw + 2, Height), T.Text2, Draw.Line);
            if (working) return;
            Font f = hover ? new Font(Fonts.UiSemibold, FontStyle.Underline) : Fonts.UiSemibold;
            try { Draw.Text(g, Action, f, new Rectangle(x + tw + Dpi.S(8), 0, Width - x - tw - Dpi.S(8), Height), T.Accent, Draw.Line); }
            finally { if (hover) f.Dispose(); }
        }
    }

    // Asks before an update is downloaded: Install, Release page or Not now.
    public sealed class UpdateDialog : PageForm
    {
        public UpdateDialog(Theme t, AppUpdateInfo r, bool msi, bool watching = false) : base("Update TrackVice", t)
        {
            Size = new Size(Dpi.S(700), Dpi.S(500));
            Add(new SectionTitle("TrackVice " + r.Latest + " is out"));
            Add(new SettingRow(Glyphs.Info, "Install", "You have " + Program.Version + ". Install downloads " + (msi ? AppUpdate.MsiName : AppUpdate.ExeName) + " from GitHub to a new folder under %LOCALAPPDATA%\\TrackVice, checks it against the release's " + AppUpdate.SumsName + " and installs it. TrackVice closes and opens again." + (watching ? " TrackVice restarts to update, then opens again and continues watching this device." : "") + (msi ? " Windows asks for administrator rights." : " The new TrackVice.exe replaces this one in " + System.IO.Path.GetDirectoryName(Program.Location) + "."), null));
            if (!string.IsNullOrEmpty(r.Notes))
            {
                Add(new SectionTitle("What's new"));
                Add(new SettingRow(null, "TrackVice " + r.Latest, r.Notes, null));
            }
            bClose.Text = "Not now";
            bClose.Primary = false;
            bClose.AutoWidth();
            bClose.Width = Math.Max(bClose.Width + Dpi.S(8), Dpi.S(96));
            bClose.ApplyTheme(t);
            // Docked from the right: Not now, then Release page, then Install.
            Footer("Release page", DialogResult.No, false);
            Footer("Install", DialogResult.Yes, true);
        }

        void Footer(string text, DialogResult result, bool primary)
        {
            FlatButton b = new FlatButton(text, null);
            b.Primary = primary;
            b.AutoWidth();
            b.Width = Math.Max(b.Width + Dpi.S(8), Dpi.S(96));
            b.Dock = DockStyle.Right;
            b.Click += delegate { DialogResult = result; Close(); };
            b.ApplyTheme(theme);
            Panel gap = new Panel();
            gap.Width = Dpi.S(8);
            gap.Dock = DockStyle.Right;
            footer.Controls.Add(gap);
            footer.Controls.Add(b);
            gap.BringToFront();
            b.BringToFront();
        }
    }

    // Settings > Updates > What's new: the changelog that is embedded in TrackVice.exe.
    public sealed class WhatsNewDialog : PageForm
    {
        public WhatsNewDialog(Theme t) : base("What's new in TrackVice", t)
        {
            Size = new Size(Dpi.S(760), Dpi.S(660));
            List<ChangelogSection> list = Changelog.Parse(Changelog.Embedded(), Program.Version);
            if (list.Count == 0)
            {
                Add(new SectionTitle("What's new"));
                Add(new SettingRow(Glyphs.Info, "No changelog in this copy", "This copy of TrackVice has no changelog inside it. Every release and what changed in it is on " + AppUpdate.ReleasesUrl + ".", null));
                FlatButton b = new FlatButton("Release page", null);
                b.AutoWidth();
                b.Width = Math.Max(b.Width + Dpi.S(8), Dpi.S(120));
                b.Dock = DockStyle.Left;
                b.ApplyTheme(t);
                b.Click += Safe.Wrap(delegate { UpdatesUi.OpenReleasePage(); });
                footer.Controls.Add(b);
                return;
            }
            foreach (ChangelogSection s in list)
            {
                Add(new SectionTitle(s.Title + (s.Current ? " (this version)" : "")));
                StringBuilder b = new StringBuilder();
                foreach (string item in s.Items)
                {
                    if (b.Length > 0) b.Append("\n\n");
                    b.Append("\u2022 ").Append(item);
                }
                Add(new SettingRow(null, s.Date ?? s.Version, b.ToString(), null));
            }
        }
    }

    // The helper window: what the update is doing, until TrackVice starts again.
    public sealed class UpdaterForm : Form, IUpdateProgress
    {
        readonly Label heading, status;
        readonly BusyBar bar;
        readonly Theme theme;
        bool done;
        volatile bool allowStop, stopRequested;

        public UpdaterForm(string version, Theme t)
        {
            theme = t;
            Text = "TrackVice update";
            Font = Fonts.Ui;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = true;
            ShowInTaskbar = true;
            StartPosition = FormStartPosition.CenterScreen;
            Icon appIcon = Program.AppIcon();
            if (appIcon != null) Icon = appIcon;
            ClientSize = new Size(Dpi.S(460), Dpi.S(150));
            Padding = new Padding(Dpi.S(24), Dpi.S(22), Dpi.S(24), Dpi.S(24));
            BackColor = t.Bg;
            ForeColor = t.Text;

            // The mark and the heading on one line, as in the main window.
            Panel top = new Panel();
            top.Dock = DockStyle.Top;
            top.Height = Dpi.S(36);
            top.BackColor = t.Bg;
            BrandMark mark = new BrandMark();
            mark.ApplyTheme(t);
            mark.Location = new Point(0, (top.Height - mark.Height) / 2);

            heading = new Label();
            heading.Font = Fonts.Heading;
            heading.AutoSize = false;
            heading.TextAlign = ContentAlignment.MiddleLeft;
            heading.Bounds = new Rectangle(mark.Width + Dpi.S(12), 0, Dpi.S(380), top.Height);
            heading.BackColor = t.Bg;
            heading.ForeColor = t.Text;
            heading.Text = "Updating TrackVice" + (string.IsNullOrEmpty(version) ? "" : " to " + version);
            heading.UseMnemonic = false;
            top.Controls.Add(mark);
            top.Controls.Add(heading);

            status = new Label();
            status.Dock = DockStyle.Fill;
            status.Padding = new Padding(0, Dpi.S(10), 0, 0);
            status.BackColor = t.Bg;
            status.ForeColor = t.Text2;
            status.UseMnemonic = false;
            status.Text = "Starting…";

            bar = new BusyBar();
            bar.ApplyTheme(t);
            bar.Height = Dpi.S(4);
            bar.Dock = DockStyle.Bottom;
            bar.Running = true;

            Controls.Add(status);
            Controls.Add(top);
            Controls.Add(bar);
            Draw.Follow(this, delegate { return theme; });
            FormClosing += delegate (object s, FormClosingEventArgs e)
            {
                if (done || e.CloseReason != CloseReason.UserClosing) return;
                e.Cancel = true;
                // While the update waits for another installation, Close stops it. The window stays until TrackVice has started again.
                if (allowStop && !stopRequested)
                {
                    stopRequested = true;
                    status.Text = "Stopping the update\u2026";
                }
            };
        }

        public void AllowStop(bool on)
        {
            allowStop = on;
        }

        public bool StopRequested
        {
            get { return stopRequested; }
        }

        public void Status(string text)
        {
            Ui(delegate { status.Text = ShownPath.InText(text); }, false);
        }

        public void Problem(string text)
        {
            Ui(delegate { MessageBox.Show(this, text, "TrackVice update", MessageBoxButtons.OK, MessageBoxIcon.Warning); }, true);
        }

        public void Finish()
        {
            Ui(delegate
            {
                done = true;
                Close();
            }, false);
        }

        void Ui(MethodInvoker a, bool wait)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                if (wait) Invoke(a);
                else BeginInvoke(a);
            }
            catch (InvalidOperationException) { }
        }
    }

    public sealed partial class MainForm
    {
        UpdateNote updateNote;
        AppUpdateInfo pendingUpdate;
        bool installingUpdate;
        volatile bool updateDeploying;

        // The state of this device now, read fresh each time. Runs on any thread.
        UpdateContext UpdateContextNow()
        {
            UpdateContext c = new UpdateContext();
            c.Window = true;
            c.Screenshot = start.Shot != null;
            bool system = false;
            try
            {
                using (System.Security.Principal.WindowsIdentity id = System.Security.Principal.WindowsIdentity.GetCurrent()) system = id.IsSystem;
            }
            catch (Exception) { }
            bool ts = false;
            try
            {
                foreach (string n in new string[] { "TSManager", "TsProgressUI" })
                {
                    Process[] ps = Process.GetProcessesByName(n);
                    if (ps.Length > 0) ts = true;
                    foreach (Process p in ps) p.Dispose();
                }
            }
            catch (Exception) { }
            using (LiveRegistry reg = new LiveRegistry()) UpdateGate.ReadDevice(c, reg, Environment.UserName, system, ts);
            return c;
        }

        // What stops usage data here, or null: the same places that stop an update check, but not the update policy.
        // Usage data has its own policy value, which UsageData reads.
        string UsageBlocked()
        {
            UpdateContext c = UpdateContextNow();
            c.Policy = false;
            return UpdateGate.Reason(c);
        }

        // Screenshots of usage data: the question, and What is sent with made-up counts and a made-up install ID.
        Form ShotUsage()
        {
            if (start.Page == "usage-ask") return new UsageAskForm(theme);
            MemorySettingStore store = new MemorySettingStore();
            store.Set(UsageData.StateKey, "on");
            store.Set(UsageData.IdKey, "7b0c1e52-3f8a-4d19-9a64-5e2d8c01b7f3");
            store.Set(UsageData.PendingKey, "2026-12-04:starts=2;watch_agent=6;watch_intune=3;follow_this_pc=1;overview=9;wall=1;open_logvice=4;open_policyvice=1;collect_diagnostics=1;check_setup=2;wizard_start=1;wizard_done=1;settings=3");
            UsageData u = new UsageData(store, new LiveRegistry(), Telemetry.Info, delegate { return new DateTime(2026, 12, 5, 9, 30, 0); });
            u.Env = delegate
            {
                UsageEnvironment e = new UsageEnvironment();
                e.Version = Program.Version;
                e.WindowsBuild = "26100";
                e.WindowsVersion = "24H2";
                e.DotNetRelease = "533320";
                e.Theme = "dark";
                e.Language = "en-US";
                e.InstallType = "msi";
                e.Customers = "2-5";
                e.Destinations = "azure,share";
                e.Ways = "intune,ts";
                return e;
            };
            return new UsageForm(theme, u, null);
        }

        // Starts usage data for this run, and asks the question once when nobody has decided.
        void StartUsage()
        {
            Telemetry.Gate = UsageBlocked;
            Telemetry.Start(start.Shot != null);
            if (start.Shot != null || start.Demo != null || !Telemetry.CanAsk) return;
            System.Windows.Forms.Timer ask = new System.Windows.Forms.Timer();
            ask.Interval = 4000;
            ask.Tick += Safe.Wrap(delegate
            {
                ask.Stop();
                ask.Dispose();
                if (IsDisposed || !Telemetry.CanAsk || Form.ActiveForm != this) return;
                using (UsageAskForm f = new UsageAskForm(theme))
                {
                    f.ShowDialog(this);
                    Telemetry.Data.SetOn(f.TurnOn);
                    if (f.TurnOn) Telemetry.Count("starts");
                }
            });
            ask.Start();
        }

        // What stops an update check here.
        string UpdateBlocked()
        {
            return UpdateGate.Reason(UpdateContextNow());
        }

        // What stops an install here, read when Install is pressed. Following a deployment is not a reason.
        string InstallBlocked()
        {
            return UpdateGate.InstallReason(UpdateContextNow());
        }

        // Only for LogVice's gate, which still treats a followed deployment as one.
        void RefreshUpdateDeploying()
        {
            updateDeploying = engine != null && engine.Mode == Modes.Live && UpdateGate.Deploying(engine.S, DateTime.UtcNow);
        }

        // Right after the window is shown, then every 6 hours while TrackVice is open. Not waiting for the device to load.
        void StartUpdateCheck()
        {
            if (start.Shot != null) return;
            UpdatesUi.Wire();
            AppUpdate.Gate = UpdateBlocked;
            UpdatesUi.Install = delegate (AppUpdateInfo r) { UpdateInvoke(delegate { InstallUpdate(r); }); };
            FormClosed += delegate { if (AppUpdate.HandedOff) Environment.Exit(0); };
            ThreadPool.QueueUserWorkItem(delegate { AppUpdate.CleanUp(); UpdateFolder.CleanUpLater(); });
            StartUsage();
            // An install was started before this start: say so when it did not change the version.
            string expected = Prefs.Get(AppUpdate.ExpectedPref, "");
            if (expected.Length > 0)
            {
                Prefs.Set(AppUpdate.ExpectedPref, null);
                string still = AppUpdate.NotInstalled(expected, Program.Version);
                if (still == null) Telemetry.Count("update_installed");
                if (still != null)
                {
                    System.Windows.Forms.Timer once = new System.Windows.Forms.Timer();
                    once.Interval = 1500;
                    once.Tick += Safe.Wrap(delegate
                    {
                        once.Stop();
                        once.Dispose();
                        if (IsDisposed) return;
                        if (MessageBox.Show(this, still + "\r\n\r\nOpen the release page?", "Update TrackVice", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                            try { LaunchGuard.OpenWeb(AppUpdate.ReleasesUrl); } catch (Exception) { }
                    });
                    once.Start();
                }
            }
            // At once, then every 6 hours, one check at a time: the version card on Overview runs it and shows the answer.
            OpenVersionCard();
        }

        void UpdateFound(AppUpdateInfo r)
        {
            if (r == null || r.Error != null) return;
            UpdatesUi.Last = r;
            if (!r.Newer) return;
            pendingUpdate = r;
            ShowUpdateNote(r);
        }

        void ShowUpdateNote(AppUpdateInfo r)
        {
            if (updateNote == null)
            {
                updateNote = new UpdateNote();
                updateNote.Dock = DockStyle.Right;
                updateNote.InstallClicked += Safe.Wrap(delegate
                {
                    if (pendingUpdate == null) return;
                    InstallUpdate(pendingUpdate);
                });
                themed.Add(updateNote);
                statusBar.Controls.Add(updateNote);
                statusLeft.BringToFront();
                updateNote.ApplyTheme(theme);
            }
            updateNote.Say("TrackVice " + r.Latest + " is out.", true);
            updateNote.Visible = true;
        }

        // The release was checked before its files were attached: look at it again now, then install or open the page.
        void LookAgainThenInstall(AppUpdateInfo r, bool msi)
        {
            installingUpdate = true;
            if (updateNote != null) updateNote.Say("Checking the release\u2026", false);
            Thread th = new Thread(delegate ()
            {
                InstallChoice c = AppUpdate.ResolveForInstall(r, msi, AppUpdate.Check);
                UpdateInvoke(delegate
                {
                    installingUpdate = false;
                    if (c.Info != null && c.Info.Newer) { pendingUpdate = c.Info; UpdatesUi.Last = c.Info; }
                    if (c.Install) { InstallUpdate(c.Info); return; }
                    if (updateNote != null && c.Info != null) { updateNote.Say(c.Note.Length > 0 ? c.Note : "TrackVice " + c.Info.Latest + " is out.", true); updateNote.Visible = true; }
                    try { LaunchGuard.OpenWeb(LaunchGuard.WebLinkOr(c.Info.Url, AppUpdate.ReleasesUrl)); } catch (Exception) { }
                });
            });
            th.IsBackground = true;
            th.Start();
        }

        void InstallUpdate(AppUpdateInfo r)
        {
            if (r == null || installingUpdate) return;
            bool msi = AppUpdate.IsInstalled;
            if (!r.CanInstallWith(msi)) { LookAgainThenInstall(r, msi); return; }
            string why = InstallBlocked();
            if (why != null)
            {
                string text = "TrackVice " + r.Latest + " is out. " + why + "\r\n\r\nOpen the release page?";
                if (MessageBox.Show(this, text, "Update TrackVice", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                    try { LaunchGuard.OpenWeb(LaunchGuard.WebLinkOr(r.Url, AppUpdate.ReleasesUrl)); } catch (Exception) { }
                return;
            }
            DialogResult a;
            bool resume = engine != null && engine.Mode == Modes.Live && watching;
            using (UpdateDialog d = new UpdateDialog(theme, r, msi, resume)) a = d.ShowDialog(this);
            if (a == DialogResult.No) { try { LaunchGuard.OpenWeb(LaunchGuard.WebLinkOr(r.Url, AppUpdate.ReleasesUrl)); } catch (Exception) { } return; }
            if (a != DialogResult.Yes) return;
            why = InstallBlocked();
            if (why != null)
            {
                MessageBox.Show(this, "TrackVice " + r.Latest + " is out. " + why, "Update TrackVice", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            installingUpdate = true;
            if (updateNote != null) updateNote.Say("Downloading TrackVice " + r.Latest + "…", false);
            string[] reopen = engine == null ? null : AppUpdate.ReopenArgs(engine.Mode, engine.S.SourcePath, resume);
            Thread th = new Thread(delegate ()
            {
                string file = null, err = null, hash = null;
                try { file = AppUpdate.Prepare(r, delegate (int pct) { UpdateInvoke(delegate { if (updateNote != null) updateNote.Say("Downloading TrackVice " + r.Latest + "… " + pct + " %", false); }); }, out hash); }
                catch (Exception ex) { err = ex.Message; }
                UpdateInvoke(delegate
                {
                    installingUpdate = false;
                    if (err == null)
                    {
                        try
                        {
                            if (updateNote != null) updateNote.Say("Installing TrackVice " + r.Latest + "…", false);
                            Prefs.Set(AppUpdate.ExpectedPref, r.Latest);
                            AppUpdate.Launch(file, hash, reopen);
                            AppUpdate.HandedOff = true;
                            Hide();
                            Close();
                            return;
                        }
                        catch (Exception ex) { err = ex.Message; }
                    }
                    if (updateNote != null) updateNote.Say("TrackVice " + r.Latest + " is out.", true);
                    if (MessageBox.Show(this, "TrackVice " + r.Latest + " could not be installed automatically.\r\n\r\n" + err + "\r\n\r\nOpen the release page to download it?", "Update TrackVice", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                        try { LaunchGuard.OpenWeb(LaunchGuard.WebLinkOr(r.Url, AppUpdate.ReleasesUrl)); } catch (Exception) { }
                });
            });
            th.IsBackground = true;
            th.Start();
        }

        void UpdateInvoke(MethodInvoker a)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(a); } catch (InvalidOperationException) { }
        }

        public static readonly string[] UpdatePages = { "updates", "update", "update-note", "updater" };

        // Screenshots: Settings > Updates, the question before Install, the status bar line and the helper window.
        Form ShotUpdate()
        {
            AppUpdateInfo demo = UpdatesUi.DemoInfo();
            switch (start.Page)
            {
                case "updates":
                    if (start.Select == "latest") { demo.Newer = false; demo.Latest = Program.Version; }
                    if (start.UpdateState == "waiting" || start.UpdateState == "untrusted") demo = UpdatesUi.DemoFailed(start.UpdateState);
                    UpdatesUi.Demo = demo;
                    SettingsDialog sd = new SettingsDialog(theme, SettingsCatalog.Updates);
                    return sd;
                case "update": return new UpdateDialog(theme, demo, true);
                case "updater":
                    UpdaterForm f = new UpdaterForm(demo.Latest, theme);
                    f.Shown += delegate { f.Status("Installing TrackVice " + demo.Latest + ". Windows asks for administrator rights."); };
                    return f;
                default:
                    pendingUpdate = demo;
                    ShowUpdateNote(demo);
                    return null;
            }
        }
    }
}
