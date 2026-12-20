namespace TrackVice
{
    using System;
    using System.Drawing;
    using System.Threading;
    using System.Windows.Forms;
    using Vice.Shared;

    // The version chip and the update bar on Overview, in both layouts: TrackVice's side of src/VersionCard.cs and src/Ui.VersionCard.cs.
    public sealed partial class MainForm
    {
        VersionCardDriver versionDriver;

        // One model for the window; each Overview page has its own card that shows it.
        VersionCardDriver VersionDriver
        {
            get
            {
                if (versionDriver != null) return versionDriver;
                versionDriver = new VersionCardDriver(new CardHost(this), this);
                if (start.Shot != null) VersionHost.Shot(versionDriver.Model, start.UpdateState, Program.Version, DateTime.Now);
                FormClosed += delegate { versionDriver.Dispose(); };
                UpdatesUi.Checked = delegate (AppUpdateInfo r) { versionDriver.Model.Learned(VersionHost.ToCard(r)); };
                UpdatesUi.SettingChanged = delegate { versionDriver.Model.Refresh(); };
                return versionDriver;
            }
        }

        // One chip and one bar for each page; both show the one model of the window.
        VersionChip NewVersionChip()
        {
            VersionChip c = new VersionChip(VersionDriver.Model);
            c.Font = Fonts.Small;
            c.UiScale = Dpi.Scale;
            c.Animate = start.Shot == null;
            c.Activated += delegate { OpenSettings(SettingsCatalog.Updates, null); };
            return c;
        }

        VersionBar NewVersionBar()
        {
            VersionBar b = new VersionBar(VersionDriver.Model);
            b.Font = Fonts.Ui;
            b.UiScale = Dpi.Scale;
            return b;
        }

        const string DismissedKey = "UpdateBarDismissed";

        // The check at once when the window is shown, then every 6 hours. Not in a picture: it shows its made-up state.
        void OpenVersionCard()
        {
            if (start.Shot != null) return;
            VersionDriver.Open();
        }

        sealed class CardHost : IVersionHost
        {
            readonly MainForm f;
            bool? msi;

            public CardHost(MainForm f) { this.f = f; }

            public string Product { get { return "TrackVice"; } }
            public string Version { get { return Program.Version; } }
            public string BuildDate { get { return Program.BuildDate; } }

            public bool IsMsi
            {
                get
                {
                    if (f.start.Shot != null) return true;
                    if (!msi.HasValue) msi = AppUpdate.IsInstalled;
                    return msi.Value;
                }
            }

            public VersionCardColors Colors
            {
                get
                {
                    Theme t = f.theme ?? Theme.Light();
                    VersionCardColors c = new VersionCardColors();
                    c.Back = t.Bg.ToArgb();
                    c.Card = t.Card.ToArgb();
                    c.Line = t.Stroke.ToArgb();
                    c.Text = t.Text.ToArgb();
                    c.Text2 = t.Text2.ToArgb();
                    c.Accent = t.Accent.ToArgb();
                    c.OnAccent = t.OnAccent.ToArgb();
                    c.Hover = t.Hover.ToArgb();
                    c.Ok = t.OkFg.ToArgb();
                    c.Warn = t.WarnFg.ToArgb();
                    c.Err = t.ErrFg.ToArgb();
                    return c;
                }
            }

            public string Quiet { get { return VersionHost.Quiet(f.UpdateContextNow()); } }

            public bool PolicyOff
            {
                get
                {
                    using (LiveRegistry reg = new LiveRegistry()) return UpdateGate.BlockedByPolicy(reg);
                }
            }

            // TrackVice has one policy value for both: DisableUpdateCheck. A picture can show the card without Update.
            public bool InstallOff { get { return f.start.Shot != null && f.start.UpdateState == "noinstall"; } }

            public bool CheckOn { get { return AppUpdate.Enabled; } }

            // The newest version whose bar was closed. A picture never reads or writes it.
            string shotDismissed;
            public string DismissedVersion
            {
                get { return f.start.Shot != null ? shotDismissed : AppUpdate.Prefs.Get(DismissedKey); }
                set
                {
                    if (f.start.Shot != null) shotDismissed = value;
                    else AppUpdate.Prefs.Set(DismissedKey, string.IsNullOrEmpty(value) ? null : value);
                }
            }

            public void CheckNow(Action<VersionCheck> done)
            {
                UpdatesUi.Wire();
                // While an install runs, the answer that started it stays.
                if (f.installingUpdate && UpdatesUi.Last != null) { done(VersionHost.ToCard(UpdatesUi.Last)); return; }
                AppUpdate.CheckAsync(delegate (AppUpdateInfo r)
                {
                    f.UpdateInvoke(delegate { f.UpdateFound(r); });
                    done(VersionHost.ToCard(r));
                }, f.versionDriver != null && f.versionDriver.Model.Manual);
            }

            // Looks at the release again, then installs what it found, as the status bar's Install does.
            public void Install(VersionCheck shown, Action<VersionCheck> resolved)
            {
                AppUpdateInfo old = f.pendingUpdate ?? UpdatesUi.Last;
                Thread th = new Thread(delegate ()
                {
                    AppUpdateInfo fresh = null;
                    try { fresh = AppUpdate.Check(); }
                    catch (Exception) { fresh = null; }
                    AppUpdateInfo go = VersionHost.PickForInstall(old, fresh);
                    resolved(fresh != null && fresh.Error == null ? VersionHost.ToCard(fresh) : null);
                    f.UpdateInvoke(delegate
                    {
                        if (fresh != null && fresh.Error == null) f.UpdateFound(fresh);
                        if (go == null)
                        {
                            f.pendingUpdate = null;
                            if (f.updateNote != null) f.updateNote.Visible = false;
                            return;
                        }
                        f.InstallUpdate(go);
                    });
                });
                th.IsBackground = true;
                th.Start();
            }

            public void WhatsNew()
            {
                AppUpdateInfo r = f.pendingUpdate ?? UpdatesUi.Last;
                if (r != null && r.Newer && !string.IsNullOrEmpty(r.Notes))
                {
                    using (ReleaseNotesDialog d = new ReleaseNotesDialog(f.theme, r)) d.ShowDialog(f);
                    return;
                }
                if (r != null && r.Newer)
                {
                    try { LaunchGuard.OpenWeb(LaunchGuard.WebLinkOr(r.Url, AppUpdate.ReleasesUrl)); } catch (Exception) { }
                    return;
                }
                using (WhatsNewDialog d = new WhatsNewDialog(f.theme)) d.ShowDialog(f);
            }
        }
    }

    // What's new on the version card: the notes of the newer release, with its release page.
    public sealed class ReleaseNotesDialog : PageForm
    {
        public ReleaseNotesDialog(Theme t, AppUpdateInfo r) : base("What's new in TrackVice " + r.Latest, t)
        {
            Size = new Size(Dpi.S(700), Dpi.S(520));
            Add(new SectionTitle("TrackVice " + r.Latest));
            Add(new SettingRow(null, "You have " + Program.Version, r.Notes, null));
            FlatButton b = new FlatButton("Release page", null);
            b.AutoWidth();
            b.Width = Math.Max(b.Width + Dpi.S(8), Dpi.S(120));
            b.Dock = DockStyle.Left;
            b.ApplyTheme(t);
            string url = LaunchGuard.WebLinkOr(r.Url, AppUpdate.ReleasesUrl);
            b.Click += Safe.Wrap(delegate { try { LaunchGuard.OpenWeb(url); } catch (Exception) { } });
            footer.Controls.Add(b);
        }
    }
}
