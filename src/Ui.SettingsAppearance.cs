namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Windows.Forms;

    // Settings > Appearance: the layout, the range pages start with, the sidebar and the row size of Watch.
    public sealed partial class SettingsDialog
    {
        // The layout the window shows now, or null to read the saved choice. Set by the window before Settings opens.
        public string LayoutNow;
        // The layout picked in this dialog, or null when it was not changed. The window applies it when Settings closes.
        public string LayoutPicked;

        void BuildAppearance(List<Control> l)
        {
            PolicyLock fixedLayout;
            string policy = locks.TryGetValue("layout", out fixedLayout) ? fixedLayout.Value : null;
            string shown = LayoutChoice.Resolve(policy, LayoutNow ?? Prefs.Get(LayoutChoice.PrefKey, null), null, false);
            Segmented segLayout = new Segmented("Classic", "New");
            // A layout picked or imported in this dialog and not yet used shows as the choice.
            string choice = policy == null && LayoutPicked != null ? LayoutPicked : shown;
            segLayout.Selected = choice == LayoutChoice.New ? 1 : 0;
            segLayout.Changed += Safe.Wrap(delegate
            {
                string pick = segLayout.Selected == 1 ? LayoutChoice.New : LayoutChoice.Classic;
                Prefs.Set(LayoutChoice.PrefKey, pick);
                LayoutPicked = pick == shown ? null : pick;
                if (LayoutChanged != null) LayoutChanged(this, EventArgs.Empty);
            });
            l.Add(Bind("layout", new SettingRow(Glyphs.Theme, "Use the new layout", null, segLayout)));

            DropButton range = new DropButton(TimeRange.Parse(Prefs.Get("TimeRange", null)).Label);
            range.MinWidth = Dpi.S(160);
            range.Fit();
            range.Click += Safe.Wrap(delegate
            {
                ContextMenuStrip m = Menus.New(theme);
                TimeRange now = TimeRange.Parse(Prefs.Get("TimeRange", null));
                foreach (TimeRange r in TimeRange.All)
                {
                    TimeRange pick = r;
                    Menus.Add(m, pick.Label, delegate
                    {
                        Prefs.Set("TimeRange", pick.Id);
                        range.Text = pick.Label;
                    }).Checked = pick == now;
                }
                m.Show(range, new Point(0, range.Height));
            });
            l.Add(Bind("timerange", new SettingRow(Glyphs2.Calendar, "Start with time range", null, range)));

            Toggle fold = new Toggle();
            fold.On = Prefs.GetBool("SidebarFolded", false);
            fold.Changed += Safe.Wrap(delegate
            {
                Prefs.SetBool("SidebarFolded", fold.On);
                if (SidebarChanged != null) SidebarChanged(this, EventArgs.Empty);
            });
            l.Add(Bind("sidebar", new SettingRow(Glyphs2.Apps, "Fold the sidebar", null, fold)));

            Segmented rows = new Segmented("Comfortable", "Compact");
            rows.AccessibleName = "Row size";
            rows.Selected = WatchPrefs.Current != null && WatchPrefs.Current.Compact ? 1 : 0;
            rows.Changed += Safe.Wrap(delegate
            {
                if (WatchPrefs.Current != null) WatchPrefs.Current.Compact = rows.Selected == 1;
                if (RowsChanged != null) RowsChanged(this, EventArgs.Empty);
            });
            l.Add(Bind("watchrows", new SettingRow(Glyphs2.Apps, "Row size on Watch", null, rows)));
        }
    }
}
