namespace TrackVice
{
    using System;
    using System.Drawing;
    using System.Windows.Forms;

    public sealed partial class MainForm
    {
        // The page uses the same WireSettings and AfterSettings as the classic Settings dialog.
        IShellPage MakeSettingsPage()
        {
            return new V3SettingsPage(WireSettings, AfterSettings);
        }
    }

    // Settings as a page of the new layout. It hosts the classic SettingsDialog inside the page (PageForm.EmbedIn), so
    // the subjects, the search, Changed, Reset and the locked rows are the same code as the classic window.
    public sealed class V3SettingsPage : ShellPage
    {
        readonly Action<SettingsDialog> wire, after;
        SettingsDialog dialog;
        bool activating;
        string setting, lastState;

        public V3SettingsPage(Action<SettingsDialog> wire, Action<SettingsDialog> after)
        {
            this.wire = wire;
            this.after = after;
            AccessibleName = "Settings";
        }

        public override string Id { get { return ShellPages.Settings; } }
        public override string Title { get { return "Settings"; } }

        public override void Activate(ShellContext ctx, string state)
        {
            base.Activate(ctx, state);
            Safe.Run(delegate
            {
                EndDialog();
                string page, one;
                SettingsPageState.Parse(state, out page, out one);
                // No state at all: the subject Settings was left on.
                string first = string.IsNullOrEmpty(state) ? null : page;
                Theme t = ctx.Theme != null ? ctx.Theme() : Theme;
                if (t == null) t = Theme.Named(Theme.SavedName());
                Theme = t;
                activating = true;
                try
                {
                    // A new dialog on every visit: it reads the policy locks once, when it is made.
                    SettingsDialog d = new SettingsDialog(t, first);
                    d.LayoutNow = ctx.View != null && ctx.View.NewLayout ? LayoutChoice.New : null;
                    if (wire != null) wire(d);
                    d.LeaveRequested += OnLeaveRequested;
                    d.PageShown += OnPageShown;
                    d.EmbedIn(this);
                    d.ApplyEmbeddedLook();
                    if (one != null) d.ShowPage(page, one);
                    dialog = d;
                    setting = one;
                    lastState = SettingsPageState.Make(d.CurrentPage, one);
                }
                finally { activating = false; }
            });
        }

        public override void Deactivate()
        {
            Safe.Run(delegate { EndDialog(); });
        }

        // Ends the dialog: runs its closing code (the SMS Provider is saved), then what Settings does when it closes.
        void EndDialog()
        {
            SettingsDialog d = dialog;
            if (d == null) return;
            dialog = null;
            d.LeaveRequested -= OnLeaveRequested;
            d.PageShown -= OnPageShown;
            try
            {
                lastState = SettingsPageState.Make(d.CurrentPage, setting);
                d.EndEmbedded();
                if (after != null) after(d);
            }
            finally
            {
                Controls.Remove(d);
                d.Dispose();
            }
        }

        // Esc, or code in the dialog that closes it: "Restart as administrator" is the one that needs the window to act.
        void OnLeaveRequested(object sender, EventArgs e)
        {
            SettingsDialog d = dialog;
            if (d == null) return;
            if (d.RestartRequested)
            {
                if (after != null) after(d);
                return;
            }
            d.ClearSearch();
        }

        void OnPageShown(object sender, EventArgs e)
        {
            if (activating || dialog == null) return;
            setting = null;
            lastState = SettingsPageState.Make(dialog.CurrentPage, null);
            RaiseStateChanged();
        }

        public override string SaveState()
        {
            return dialog != null ? SettingsPageState.Make(dialog.CurrentPage, setting) : lastState;
        }

        public override bool HandleKey(Keys keyData)
        {
            if (dialog == null) return false;
            if (keyData == Keys.Escape && dialog.SearchHasText) return dialog.ClearSearch();
            return false;
        }

        public override bool FocusSearch()
        {
            if (dialog == null) return false;
            dialog.FocusSearch();
            return true;
        }

        public override void ApplyTheme(Theme t)
        {
            base.ApplyTheme(t);
            if (dialog != null) dialog.Follow(t);
        }

        // Made-up data: the dialog only reads this PC's settings and registry, never the network.
        public override void Shot(ShotRequest r)
        {
            SettingsDialog.RememberPage = false;
            string state = SettingsPageState.FromSelect(r != null ? r.Select : null) ?? SettingsPageState.Make(SettingsCatalog.General, null);
            Safe.Run(delegate
            {
                if (dialog == null) Activate(Ctx ?? new ShellContext(), state);
                else
                {
                    string page, one;
                    SettingsPageState.Parse(state, out page, out one);
                    dialog.ShowPage(page, one);
                    setting = one;
                }
            });
        }
    }
}
