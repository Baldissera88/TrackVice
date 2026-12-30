namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Windows.Forms;

    // A calm bar at the top after the first device has arrived: what else there is, one button each, and Hide.
    public sealed class WhatNextBar : Panel, IThemed
    {
        public readonly Label Lead = new Label();
        public readonly FlatButton HideButton = new FlatButton("Hide", null);
        public event Action<string> Picked;
        readonly ToolTip tips = new ToolTip();
        readonly FlowLayoutPanel row = new FlowLayoutPanel();
        // The buttons that do not fit beside the text, so none is cut off in a narrow window.
        readonly FlatButton more = new FlatButton("More \u25be", null);
        readonly List<FlatButton> buttons = new List<FlatButton>();
        ContextMenuStrip menu;
        Theme theme = Theme.Light();

        public WhatNextBar()
        {
            Dock = DockStyle.Top;
            Height = Dpi.S(44);
            Padding = new Padding(Dpi.S(20), Dpi.S(6), Dpi.S(20), Dpi.S(6));
            Lead.Text = "The first device is here. What next:";
            Lead.AutoSize = true;
            Lead.Margin = new Padding(0, Dpi.S(8), Dpi.S(8), 0);
            HideButton.Compact = true;
            HideButton.AutoWidth();
            HideButton.Dock = DockStyle.Right;
            HideButton.AccessibleDescription = "Hides this bar. It does not come back.";
            row.Dock = DockStyle.Fill;
            row.WrapContents = false;
            row.AutoScroll = false;
            Controls.Add(row);
            Controls.Add(HideButton);
            row.Controls.Add(Lead);
            more.Compact = true;
            more.AutoWidth();
            more.Margin = new Padding(0, 0, Dpi.S(6), 0);
            more.Visible = false;
            more.AccessibleDescription = "What else there is";
            more.Click += Safe.Wrap(delegate { ShowMenu(); });
            row.Controls.Add(more);
            row.SizeChanged += delegate { FitButtons(); };
            Disposed += delegate { tips.Dispose(); if (menu != null) menu.Dispose(); };
        }

        public void SetItems(List<WhatNextItem> items)
        {
            foreach (FlatButton old in buttons) { row.Controls.Remove(old); old.Dispose(); }
            buttons.Clear();
            foreach (WhatNextItem i in items)
            {
                string id = i.Id;
                FlatButton b = new FlatButton(i.Title, null);
                b.Compact = true;
                b.AutoWidth();
                b.Margin = new Padding(0, 0, Dpi.S(6), 0);
                b.AccessibleDescription = i.Why;
                b.Click += Safe.Wrap(delegate { if (Picked != null) Picked(id); });
                tips.SetToolTip(b, i.Why);
                b.ApplyTheme(theme);
                b.Tag = id;
                buttons.Add(b);
                row.Controls.Add(b);
            }
            row.Controls.SetChildIndex(more, row.Controls.Count - 1);
            FitButtons();
        }

        void FitButtons()
        {
            if (row.Width <= 0) return;
            List<int> widths = new List<int>();
            foreach (FlatButton b in buttons) widths.Add(b.Width + b.Margin.Horizontal);
            int n = FirstRun.Fitting(widths, row.ClientSize.Width - Lead.PreferredWidth - Lead.Margin.Horizontal, more.Width + more.Margin.Horizontal);
            for (int i = 0; i < buttons.Count; i++) if (buttons[i].Visible != (i < n)) buttons[i].Visible = i < n;
            shownButtons = n;
            more.Visible = n < buttons.Count;
        }

        int shownButtons;

        void ShowMenu()
        {
            if (menu != null) menu.Dispose();
            menu = Menus.New(theme);
            for (int i = shownButtons; i < buttons.Count; i++)
            {
                string id = (string)buttons[i].Tag;
                Menus.Add(menu, buttons[i].Text, delegate { if (Picked != null) Picked(id); });
            }
            menu.Show(more, new Point(0, more.Height));
        }

        public void ApplyTheme(Theme t)
        {
            theme = t;
            BackColor = row.BackColor = Theme.Mix(t.Bg, t.Accent, t.IsDark ? 0.06f : 0.04f);
            Lead.ForeColor = t.Text2;
            Lead.Font = Fonts.Ui;
            foreach (Control c in row.Controls) { IThemed th = c as IThemed; if (th != null) th.ApplyTheme(t); }
            HideButton.ApplyTheme(t);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (Pen p = new Pen(theme.Divider)) e.Graphics.DrawLine(p, 0, Height - 1, Width, Height - 1);
        }
    }

    public sealed partial class MainForm
    {
        WhatNextBar whatNext;
        bool shotWhatNext;

        // The first start on this PC: no customer and no storage yet.
        bool FirstStart()
        {
            int customers = 0;
            bool storage = false;
            try { customers = CustomerUi.Book.All.Count; }
            catch (Exception) { }
            try { storage = YourStorageUi.Load() != null; }
            catch (Exception) { }
            return FirstRun.Show(true, customers, storage);
        }

        void UpdateWhatNext(bool otherBar)
        {
            bool seen = shotWhatNext || Prefs.GetBool(GettingStarted.UploadPref, false);
            bool hidden = !shotWhatNext && Prefs.GetBool(FirstRun.WhatNextPref, false);
            bool armed = shotWhatNext || Prefs.GetBool(FirstRun.WhatNextArmedPref, false);
            if (!FirstRun.ShowWhatNext(seen, armed, hidden, otherBar || WelcomeVisible))
            {
                if (whatNext != null) whatNext.Visible = false;
                return;
            }
            if (whatNext == null)
            {
                whatNext = new WhatNextBar();
                whatNext.Picked += delegate (string id) { Safe.Run(delegate { WhatNextPicked(id); }); };
                whatNext.HideButton.Click += Safe.Wrap(delegate
                {
                    Remember(FirstRun.WhatNextPref, "1");
                    whatNext.Visible = false;
                    Status("What next is hidden.");
                });
                themed.Add(whatNext);
                Controls.Add(whatNext);
                Controls.SetChildIndex(whatNext, Controls.GetChildIndex(busyBar));
                whatNext.ApplyTheme(theme);
            }
            bool storage = false;
            try { storage = YourStorageUi.Load() != null; }
            catch (Exception) { }
            bool vault = !shotWhatNext && !string.IsNullOrEmpty(Prefs.Get("VaultAddress", null));
            whatNext.SetItems(FirstRun.Items(storage || shotWhatNext, vault));
            whatNext.Visible = true;
        }

        void WhatNextPicked(string id)
        {
            switch (id)
            {
                case FirstRun.Publish:
                    using (PublishDialog d = PublishDialog.ForCustomer(theme)) d.ShowDialog(this);
                    break;
                case FirstRun.Share:
                    using (CustomersPage p = new CustomersPage(theme, CustomerUi.Book)) p.ShowDialog(this);
                    Status("The Key Vault part of Customers saves the customers for a colleague or another PC.");
                    break;
                case FirstRun.Diagnostics:
                    Status("Pick a device in the list, then Collect diagnostics.");
                    OpenRemote(RemoteDialog.Agents);
                    break;
                case FirstRun.Report:
                    OverviewReport();
                    break;
            }
        }

        // --page whatnext: the bar over the demo, as after the first device.
        void ShotWhatNext()
        {
            shotWhatNext = true;
            UpdateWhatNext(false);
        }
    }
}
