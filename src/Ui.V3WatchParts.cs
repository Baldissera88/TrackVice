namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Windows.Forms;

    // The line over Watch in the new layout: where the device is, its facts, how it is watched and the Watch or Pause button.
    public sealed class V3WatchHead : Panel, IThemed
    {
        readonly Crumb crumb = new Crumb();
        readonly FactChips chips = new FactChips();
        readonly V3StatusText status = new V3StatusText();
        readonly FlatButton bWatch = new FlatButton("Watch", Glyphs.Watch);
        Theme theme = Theme.Light();
        public event EventHandler WatchClicked;

        public V3WatchHead()
        {
            Dock = DockStyle.Top;
            Height = Dpi.S(52);
            DoubleBuffered = true;
            AccessibleName = "Device";
            bWatch.Compact = true;
            bWatch.Outline = true;
            bWatch.AutoWidth();
            bWatch.Click += Safe.Wrap(delegate { if (WatchClicked != null) WatchClicked(this, EventArgs.Empty); });
            Controls.Add(crumb);
            Controls.Add(chips);
            Controls.Add(status);
            Controls.Add(bWatch);
            Resize += delegate { Place(); };
        }

        public void Set(V3WatchState w, DateTime nowUtc)
        {
            if (w == null || w.S == null)
            {
                crumb.ShowPage("Watch");
                chips.Items = new string[0];
                status.Set("", 0);
                bWatch.Visible = false;
                Place();
                return;
            }
            crumb.ShowDevice(WatchHeadCustomer(w), w.Computer);
            chips.Items = w.Facts ?? new string[0];
            status.Set(WatchHead.Status(w.Mode, w.Watching, w.LastUpdateUtc, nowUtc), WatchHead.StatusLevel(w.Mode, w.Watching));
            bWatch.Visible = WatchHead.CanWatch(w.Mode) || w.Watching;
            bWatch.Text = WatchHead.ButtonText(w.Mode, w.Watching);
            bWatch.Glyph = w.Watching ? Glyphs.Watch : Glyphs.Watch;
            bWatch.Enabled = w.CanWatch || w.Watching;
            bWatch.AutoWidth();
            Place();
        }

        static string WatchHeadCustomer(V3WatchState w)
        {
            if (!string.IsNullOrEmpty(w.Customer)) return w.Customer;
            return !string.IsNullOrEmpty(w.ModeText) ? w.ModeText : "This PC";
        }

        void Place()
        {
            int pad = Dpi.S(24), gap = Dpi.S(12);
            int cy = Height / 2;
            int right = Width - pad;
            if (bWatch.Visible)
            {
                bWatch.Location = new Point(right - bWatch.Width, cy - bWatch.Height / 2);
                right = bWatch.Left - gap;
            }
            int sw = status.PreferredWidth;
            bool statusFits = right - pad - sw > Dpi.S(260);
            status.Visible = statusFits;
            if (statusFits)
            {
                status.SetBounds(right - sw, cy - Dpi.S(12), sw, Dpi.S(24));
                right = status.Left - gap;
            }
            int cw = Math.Min(crumb.PreferredWidth, Math.Max(Dpi.S(120), (right - pad) / 2));
            crumb.SetBounds(pad, cy - crumb.Height / 2, cw, crumb.Height);
            int fx = crumb.Right + gap;
            chips.SetBounds(fx, cy - chips.Height / 2, Math.Max(0, right - fx), chips.Height);
        }

        public void ApplyTheme(Theme t)
        {
            theme = t;
            BackColor = t.Bg;
            crumb.ApplyTheme(t);
            chips.ApplyTheme(t);
            status.ApplyTheme(t);
            bWatch.ApplyTheme(t);
            Invalidate(true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (Pen p = new Pen(theme.Divider)) e.Graphics.DrawLine(p, 0, Height - 1, Width, Height - 1);
        }
    }

    // "Watching \u00b7 updated 4 s ago" with a dot in front: green while watching, grey otherwise.
    public sealed class V3StatusText : FlatControl
    {
        string text = "";
        int level;

        public V3StatusText()
        {
            TabStop = false;
            AccessibleRole = AccessibleRole.StaticText;
            SetStyle(ControlStyles.Selectable, false);
        }

        public void Set(string t, int lv)
        {
            t = t ?? "";
            if (t == text && lv == level) return;
            text = t;
            level = lv;
            AccessibleName = t;
            Invalidate();
        }

        public int PreferredWidth
        {
            get { return text.Length == 0 ? 0 : Draw.Measure(text, Fonts.Small).Width + Dpi.S(22); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Bg);
            if (text.Length == 0) return;
            Color c = level == WatchHead.Good ? T.OkFg : T.Text3;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            int d = Dpi.S(8);
            using (SolidBrush b = new SolidBrush(c)) g.FillEllipse(b, 0, (Height - d) / 2, d, d);
            Draw.Text(g, text, Fonts.Small, new Rectangle(Dpi.S(16), 0, Width - Dpi.S(16), Height), level == WatchHead.Good ? T.OkFg : T.Text2, Draw.Line);
        }
    }

    // The card at the top of Watch: a ring, the state, what failed or runs, and the main buttons.
    public sealed class V3WatchCard : FlatControl
    {
        public readonly FlatButton bTicket = new FlatButton("Copy for ticket", Glyphs.Copy);
        public readonly FlatButton bShare = new FlatButton("Share live view", Glyphs2.Sync);
        public readonly FlatButton bLogs = new FlatButton("Open in LogVice", Glyphs.Log);
        public readonly FlatButton bDiag = new FlatButton("Collect diagnostics", Glyphs.Log);
        string kicker = "", title = "", line = "";
        // The title is fitted to two lines for the width it gets: fewer names first, then an ellipsis.
        Session titleSession;
        State titleState;
        string fitted;
        int fittedFor = -1;
        double progress;
        int level;
        bool noNumber, noShare;
        readonly Hero.Glide glide;
        readonly V3FoldChevron fold = new V3FoldChevron();
        public event Action FoldClicked;

        public V3WatchCard()
        {
            TabStop = false;
            AccessibleRole = AccessibleRole.Grouping;
            AccessibleName = "Deployment";
            glide = new Hero.Glide(this, 180);
            bTicket.Primary = true;
            foreach (FlatButton b in new FlatButton[] { bTicket, bShare, bLogs, bDiag })
            {
                b.Compact = true;
                b.AutoWidth();
                if (b != bTicket) b.Outline = true;
                Controls.Add(b);
            }
            bShare.Visible = false;
            bDiag.Visible = false;
            fold.SetTip("Fold the top");
            fold.Click += delegate { if (FoldClicked != null) FoldClicked(); };
            Controls.Add(fold);
        }

        public override void ApplyTheme(Theme t)
        {
            base.ApplyTheme(t);
            foreach (FlatButton b in new FlatButton[] { bTicket, bShare, bLogs, bDiag }) b.ApplyTheme(t);
            fold.ApplyTheme(t);
        }

        public void Set(V3WatchState w)
        {
            if (w == null || w.S == null)
            {
                kicker = "";
                title = "Nothing to watch yet";
                titleSession = null;
                fittedFor = -1;
                line = "Open a device from Devices, or follow this PC.";
                progress = 0;
                noNumber = true;
                level = WatchHead.Quiet;
                bShare.Visible = bDiag.Visible = false;
                bTicket.Enabled = false;
                Relay();
                Invalidate();
                return;
            }
            Session s = w.S;
            State o = w.Overall;
            HeroText words = w.Words ?? new HeroText();
            noNumber = words.NoNumber;
            noShare = noNumber || words.NoPercent;
            kicker = noNumber ? (words.StateWords ?? "").ToUpperInvariant() : WatchHead.Kicker(o, w.Elapsed);
            if (noNumber)
            {
                title = words.Lead;
                line = (words.Details.Length > 0 ? words.Details[0] : "") + (words.Foot != null ? " " + words.Foot : "");
            }
            else
            {
                title = WatchHead.Title(s, o);
                titleSession = s;
                titleState = o;
                line = WatchHead.Line(s, o);
                if (words.NoPercent && o == State.Installing) line += " " + DevicePercent.NoTotal;
                else if (o == State.Installing && words.Lead.Length > 0) line += " " + words.Lead + (words.Details.Length > 0 ? ", " + words.Details[0] : "") + ".";
            }
            if (noNumber) titleSession = null;
            fittedFor = -1;
            progress = Math.Max(0, Math.Min(1, w.Progress));
            glide.To(progress);
            level = WatchHead.OverallLevel(s, o, noNumber);
            bTicket.Enabled = s.Items.Count > 0 || !string.IsNullOrEmpty(s.User);
            bShare.Visible = w.LiveShown;
            bDiag.Visible = w.DiagShown;
            Relay();
            Invalidate();
        }

        static int Pad { get { return Dpi.S(20); } }
        static int RingSize { get { return Dpi.S(96); } }
        // The chevron in the corner: the buttons and the words keep clear of it.
        static int FoldRoom { get { return Dpi.S(36); } }
        bool Wide(int width) { return width >= Dpi.S(900); }

        int ButtonsHeight(int width)
        {
            int rows = VisibleButtons().Count > 2 ? 2 : 1;
            return rows * Dpi.S(40) + (rows - 1) * Dpi.S(8);
        }

        List<FlatButton> VisibleButtons()
        {
            List<FlatButton> l = new List<FlatButton>();
            foreach (FlatButton b in new FlatButton[] { bTicket, bShare, bLogs, bDiag }) if (b.Visible) l.Add(b);
            return l;
        }

        int TextWidth(int width)
        {
            int w = width - Pad * 2 - RingSize - Dpi.S(24) - FoldRoom;
            if (Wide(width)) w -= Dpi.S(380) + Dpi.S(24);
            return Math.Max(Dpi.S(160), w);
        }

        // The title for this text width, in two lines at most.
        string Title(int tw)
        {
            if (fittedFor == tw && fitted != null) return fitted;
            int one = Math.Max(1, Draw.WrapHeight("Ag", Fonts.Display, tw));
            Func<string, int> lines = delegate (string t) { return (int)Math.Round(Draw.WrapHeight(t, Fonts.Display, tw) / (double)one); };
            fitted = titleSession != null
                ? WatchSummary.FitTitle(titleSession, titleState, lines, 2)
                : WatchSummary.FitLines(new List<string> { title }, lines, 2);
            fittedFor = tw;
            return fitted;
        }

        int TextHeight(int width)
        {
            int tw = TextWidth(width);
            int h = Fonts.SmallSemibold.Height + Dpi.S(4) + Draw.WrapHeight(Title(tw), Fonts.Display, tw) + Dpi.S(6) + Draw.WrapHeight(line, Fonts.Ui, tw);
            return h;
        }

        public int Measure(int width)
        {
            int content = Math.Max(RingSize, TextHeight(width));
            if (Wide(width)) content = Math.Max(content, ButtonsHeight(width));
            else content += Dpi.S(16) + ButtonsHeight(width);
            return content + Pad * 2;
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            Relay();
        }

        void Relay()
        {
            if (Width > 0) fold.SetBounds(Width - Dpi.S(12) - fold.Width, Dpi.S(12), fold.Width, fold.Height);
            List<FlatButton> bs = VisibleButtons();
            if (bs.Count == 0 || Width <= 0) return;
            int gap = Dpi.S(8), bh = Dpi.S(40);
            int cols = 2;
            int areaW, x0, y0;
            if (Wide(Width))
            {
                areaW = Dpi.S(380);
                x0 = Width - Pad - FoldRoom - areaW;
                y0 = (Height - ButtonsHeight(Width)) / 2;
            }
            else
            {
                areaW = Width - Pad * 2;
                x0 = Pad;
                y0 = Height - Pad - ButtonsHeight(Width);
            }
            if (bs.Count == 1) cols = 1;
            int bw = (areaW - gap * (cols - 1)) / cols;
            for (int k = 0; k < bs.Count; k++)
            {
                int c = k % cols, r = k / cols;
                bs[k].SetBounds(x0 + c * (bw + gap), y0 + r * (bh + gap), c == cols - 1 ? areaW - c * (bw + gap) : bw, bh);
            }
            // A button alone in its row takes the whole row.
            if (bs.Count == 3) bs[2].SetBounds(x0, bs[2].Top, areaW, bh);
        }

        Color Accent()
        {
            return V3Look.Watch(T, level);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Bg);
            Color ac = Accent();
            bool bad = level == WatchHead.Bad;
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Shapes.Fill(g, r, Dpi.S(14), T.Card);
            Shapes.Stroke(g, r, Dpi.S(14), bad ? T.ErrFg : T.Divider, 1f);
            int rs = RingSize;
            RectangleF rr = new RectangleF(Pad + Dpi.S(4), Wide(Width) ? (Height - rs) / 2f : Pad, rs, rs);
            Hero.Ring(g, rr, noShare ? 0 : glide.Value, Dpi.S(9), ac, Theme.Mix(T.Card, T.Text3, 0.35f));
            string pct = noShare ? "\u2013" : ((int)Math.Round(glide.Value * 100)).ToString() + "%";
            Draw.Text(g, pct, Hero.Number(T), Rectangle.Round(rr), T.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            int x = Pad + Dpi.S(4) + rs + Dpi.S(24), tw = TextWidth(Width);
            int th = TextHeight(Width);
            int y = Wide(Width) ? Math.Max(Pad, (Height - th) / 2) : Pad;
            Draw.Text(g, kicker, Fonts.SmallSemibold, new Rectangle(x, y, tw, Fonts.SmallSemibold.Height + 2), ac, Draw.Line);
            y += Fonts.SmallSemibold.Height + Dpi.S(4);
            string tt = Title(tw);
            int hh = Draw.WrapHeight(tt, Fonts.Display, tw);
            Draw.Text(g, tt, Fonts.Display, new Rectangle(x, y, tw, hh), T.Text, Draw.Wrap);
            y += hh + Dpi.S(6);
            Draw.Text(g, line, Fonts.Ui, new Rectangle(x, y, tw, Draw.WrapHeight(line, Fonts.Ui, tw) + 2), T.Text2, Draw.Wrap);
        }
    }

    // The tabs over the list: Items 68, Timeline 164, Gantt, Findings 2, Session.
    public sealed class V3WatchTabs : FlatControl
    {
        readonly List<string> names = new List<string>();
        int selected;
        public event EventHandler SelectedChanged;
        public event Action ExpandAllClicked, CollapseAllClicked;
        public event Action<bool> RowsChanged;
        // Expand all, Collapse all and the row size switch, on the right of the row. Only the Items tab has them.
        readonly FlatButton bExpand = new FlatButton("Expand all", null);
        readonly FlatButton bCollapse = new FlatButton("Collapse all", null);
        readonly Segmented rows = new Segmented("Comfortable", "Compact");
        // The row size as one small button when the switch does not fit: it names the size a click goes to.
        readonly FlatButton bRows = new FlatButton("Compact", null);
        readonly ToolTip tip = new ToolTip();
        bool toolsShown = true, compact, setting;

        public bool ToolsShown
        {
            get { return toolsShown; }
            set { toolsShown = value; LayTools(); }
        }

        public bool Compact
        {
            get { return compact; }
            set
            {
                bool was = compact;
                compact = value;
                setting = true;
                rows.Selected = value ? 1 : 0;
                setting = false;
                bRows.Text = RowsText(value);
                bRows.AccessibleName = "Row size: " + (value ? "compact" : "comfortable");
                if (was != value) LayTools();
            }
        }

        public static string RowsText(bool compact) { return compact ? "Comfortable" : "Compact"; }

        public V3WatchTabs()
        {
            TabStop = true;
            AccessibleRole = AccessibleRole.PageTabList;
            AccessibleName = "View";
            Height = Dpi.S(56);
            foreach (FlatButton b in new FlatButton[] { bExpand, bCollapse })
            {
                b.Quiet = true;
                b.Compact = true;
                b.Height = Dpi.S(30);
                b.AutoWidth();
                b.AccessibleName = b.Text;
                Controls.Add(b);
            }
            bExpand.Click += delegate { if (ExpandAllClicked != null) ExpandAllClicked(); };
            bCollapse.Click += delegate { if (CollapseAllClicked != null) CollapseAllClicked(); };
            rows.Height = Dpi.S(30);
            rows.AccessibleName = "Row size";
            rows.Changed += delegate
            {
                if (setting) return;
                compact = rows.Selected == 1;
                if (RowsChanged != null) RowsChanged(compact);
            };
            tip.SetToolTip(rows, "Row size");
            Controls.Add(rows);
            bRows.Quiet = true;
            bRows.Compact = true;
            bRows.Height = Dpi.S(30);
            bRows.AutoWidth();
            bRows.AccessibleName = "Row size: comfortable";
            bRows.Click += delegate
            {
                Compact = !compact;
                if (RowsChanged != null) RowsChanged(compact);
            };
            tip.SetToolTip(bRows, "Row size");
            Controls.Add(bRows);
            Resize += delegate { LayTools(); };
        }

        public override void ApplyTheme(Theme t)
        {
            base.ApplyTheme(t);
            bExpand.ApplyTheme(t);
            bCollapse.ApplyTheme(t);
            bRows.ApplyTheme(t);
            rows.ApplyTheme(t);
        }

        // From the right: the row size, Collapse all, Expand all. When the room is short the row size becomes one small
        // button and Expand all and Collapse all go first (a header click still folds); the row size is also in Settings > Appearance.
        void LayTools()
        {
            bool on = toolsShown && selected == 0 && Width > 0;
            int left = names.Count > 0 ? TabRect(names.Count - 1).Right + Dpi.S(16) : Dpi.S(12);
            int gap = Dpi.S(6);
            int room = Width - Dpi.S(12) - left;
            // The button fits the longer of its two words, so it does not move when it flips.
            int toggleW = Math.Max(Draw.Measure(RowsText(true), Fonts.Ui).Width, Draw.Measure(RowsText(false), Fonts.Ui).Width) + Dpi.S(24);
            int[] plan = WatchTools.Plan(on ? room : -1, rows.Width, toggleW, bExpand.Width, bCollapse.Width, gap);
            bool showSeg = plan[0] == 2, showToggle = plan[0] == 1, showButtons = plan[1] == 1;
            int x = Width - Dpi.S(12);
            rows.Visible = showSeg;
            bRows.Visible = showToggle;
            if (showSeg) { x -= rows.Width; rows.Location = new Point(x, (Height - rows.Height) / 2); x -= gap; }
            if (showToggle) { bRows.Width = toggleW; x -= toggleW; bRows.Location = new Point(x, (Height - bRows.Height) / 2); x -= gap; }
            bCollapse.Visible = bExpand.Visible = showButtons;
            if (!showButtons) return;
            x -= bCollapse.Width; bCollapse.Location = new Point(x, (Height - bCollapse.Height) / 2); x -= gap;
            x -= bExpand.Width; bExpand.Location = new Point(x, (Height - bExpand.Height) / 2);
        }

        public int Selected
        {
            get { return selected; }
            set
            {
                if (value == selected || value < 0 || value >= names.Count) return;
                selected = value;
                LayTools();
                Invalidate();
                if (SelectedChanged != null) SelectedChanged(this, EventArgs.Empty);
            }
        }

        // Sets the texts without raising a change.
        public void SetTexts(params string[] t)
        {
            names.Clear();
            names.AddRange(t);
            if (selected >= names.Count) selected = 0;
            LayTools();
            Invalidate();
        }

        public void Follow(int index)
        {
            if (index < 0 || index >= names.Count || index == selected) return;
            selected = index;
            LayTools();
            Invalidate();
        }

        Rectangle TabRect(int k)
        {
            int x = Dpi.S(12);
            for (int i = 0; i < k; i++) x += Width_(i) + Dpi.S(4);
            return new Rectangle(x, Dpi.S(10), Width_(k), Dpi.S(36));
        }

        int Width_(int k)
        {
            return Draw.Measure(names[k], Fonts.Ui).Width + Dpi.S(28);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Bg);
            for (int k = 0; k < names.Count; k++)
            {
                Rectangle r = TabRect(k);
                bool sel = k == selected;
                if (sel) Shapes.Fill(g, new RectangleF(r.X, r.Y, r.Width, r.Height), Dpi.S(8), Theme.Mix(T.Card, T.Accent, T.IsDark ? 0.18f : 0.10f));
                else if (hover && r.Contains(mouse)) Shapes.Fill(g, new RectangleF(r.X, r.Y, r.Width, r.Height), Dpi.S(8), T.Hover);
                Draw.Text(g, names[k], sel ? Fonts.UiSemibold : Fonts.Ui, r, sel ? T.Text : T.Text2, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                if (Focused && sel) using (Pen p = new Pen(T.Accent, 2f)) g.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 1);
            }
            using (Pen p = new Pen(T.Divider)) g.DrawLine(p, 0, Height - 1, Width, Height - 1);
        }

        Point mouse;

        protected override void OnMouseMove(MouseEventArgs e)
        {
            mouse = e.Location;
            int k = At(e.Location);
            Cursor = k >= 0 ? Cursors.Hand : Cursors.Default;
            Invalidate();
            base.OnMouseMove(e);
        }

        int At(Point p)
        {
            for (int k = 0; k < names.Count; k++) if (TabRect(k).Contains(p)) return k;
            return -1;
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            int k = e.Button == MouseButtons.Left ? At(e.Location) : -1;
            if (k >= 0) Selected = k;
        }

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Left: case Keys.Right: case Keys.Home: case Keys.End: return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            int n = names.Count;
            if (n == 0) return;
            switch (e.KeyCode)
            {
                case Keys.Left: e.Handled = true; Selected = Math.Max(0, selected - 1); break;
                case Keys.Right: e.Handled = true; Selected = Math.Min(n - 1, selected + 1); break;
                case Keys.Home: e.Handled = true; Selected = 0; break;
                case Keys.End: e.Handled = true; Selected = n - 1; break;
            }
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    }

    // A rounded card that holds other controls.
    public sealed class V3Frame : Panel
    {
        public Theme Th = Theme.Light();

        public V3Frame()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Th.Bg);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Shapes.Fill(g, r, Dpi.S(12), Th.Card);
            Shapes.Stroke(g, r, Dpi.S(12), Th.Divider, 1f);
        }
    }

    // The items of the deployment in groups ("Still running" first, then one group per phase): a header that opens and folds,
    // and rows with an icon tile, the name, what it is, a state chip and the time. Compact rows are one line.
    public sealed class V3ItemList : RowListPanel
    {
        public sealed class Entry
        {
            public string Phase, PhaseKey, PhaseLine;
            public WatchHead.ItemRow Row;
            public WatchGroup Group;
            public string GroupKey;
            // A quiet line inside a group, not an item: the name of a nested task sequence group, or the line of the hidden
            // skipped steps, which then has a link (LinkText) that a click follows.
            public string LineText, LinkText;
            public int Indent;
        }

        // The link of a line was clicked: show or hide the skipped steps.
        public event Action LinkClicked;
        // The keys are on the line with a link in this group ("" for the line at the end of the list); null when not.
        string curLine;

        readonly List<Entry> entries = new List<Entry>();
        readonly Dictionary<string, WatchGroup> groups = new Dictionary<string, WatchGroup>();
        string selectedKey, curHead;
        bool compact;
        public event Action<string> SelectionChanged;
        public event Action FoldsChanged;
        readonly Dictionary<string, bool> chosen = new Dictionary<string, bool>();

        // The row size: one line per item, or two.
        public bool Compact
        {
            get { return compact; }
            set
            {
                if (value == compact) return;
                // The chosen row (or else the first row in sight) stays where it is on the screen.
                int y = ScrollY;
                int anchor = Map.Anchor(selectedKey != null ? IndexOfKey(selectedKey) : -1, y, ClientSize.Height);
                int off = anchor >= 0 ? Map.Top(anchor) - y : 0;
                compact = value;
                Relay();
                if (anchor >= 0) ScrollY = Map.Top(anchor) - off;
                Invalidate();
            }
        }

        // What the user opened or folded, by group key. Groups not in it are open or folded as WatchGroups says.
        public Dictionary<string, bool> Chosen { get { return chosen; } }

        public void SetChosen(IDictionary<string, bool> c)
        {
            chosen.Clear();
            if (c != null) foreach (KeyValuePair<string, bool> k in c) chosen[k.Key] = k.Value;
            Relay();
        }

        public V3ItemList() : base("Items")
        {
            EmptyText = "No items yet.";
        }

        protected override int Rows { get { return entries.Count; } }

        // A row of a folded group takes no room.
        protected override int HeightOf(int k)
        {
            if (IsHead(k)) return Dpi.S(RowSizes.NewHead(compact));
            if (IsLine(k)) return IsOpenKey(entries[k].GroupKey) ? Dpi.S(RowSizes.NewLine(compact)) : 0;
            return IsOpenKey(entries[k].GroupKey) ? Dpi.S(RowSizes.NewRow(compact)) : 0;
        }

        protected override bool IsChosen(int k)
        {
            return entries[k].Row != null && entries[k].Row.Key == selectedKey;
        }

        protected override string Say(int k)
        {
            Entry en = entries[k];
            if (IsHead(k)) return en.Phase + (IsOpenKey(en.GroupKey) ? ", open" : ", folded") + (string.IsNullOrEmpty(en.PhaseLine) ? "" : ", " + en.PhaseLine);
            if (IsLine(k)) return en.LineText + (en.LinkText != null ? ", " + en.LinkText : "");
            string t = en.Row.Name;
            foreach (string part in new string[] { en.Row.Chip, en.Row.Tag, en.Row.Sub, en.Row.Time }) if (!string.IsNullOrEmpty(part)) t += ", " + part;
            return t;
        }

        public string SelectedKey { get { return selectedKey; } }

        public void SetEntries(List<Entry> l, string select)
        {
            entries.Clear();
            groups.Clear();
            if (l != null) entries.AddRange(l);
            foreach (Entry en in entries) if (en.Row == null && en.Group != null && en.Group.Key != null) groups[en.Group.Key] = en.Group;
            if (select != null) selectedKey = select;
            if (selectedKey != null && IndexOfKey(selectedKey) < 0) selectedKey = null;
            if (curHead != null && !groups.ContainsKey(curHead)) curHead = null;
            if (curLine != null && IndexOfLink(curLine) < 0) curLine = null;
            Relay();
        }

        public void Select(string key, bool scroll)
        {
            if (key != null && IndexOfKey(key) < 0) return;
            // A refresh that keeps the same row leaves the keys on a header the user moved to.
            if (scroll || key != selectedKey) { curHead = null; curLine = null; }
            selectedKey = key;
            // A jump to an item that sits in a folded group opens the group.
            if (scroll && key != null)
            {
                string gk = entries[IndexOfKey(key)].GroupKey;
                if (gk != null && !IsOpenKey(gk)) { chosen[gk] = true; Relay(); }
            }
            Invalidate();
            if (scroll && key != null) ScrollTo(IndexOfKey(key));
        }

        int IndexOfKey(string key)
        {
            for (int k = 0; k < entries.Count; k++) if (entries[k].Row != null && entries[k].Row.Key == key) return k;
            return -1;
        }

        int IndexOfHead(string groupKey)
        {
            for (int k = 0; k < entries.Count; k++) if (IsHead(k) && entries[k].GroupKey == groupKey) return k;
            return -1;
        }

        int IndexOfLink(string groupKey)
        {
            for (int k = 0; k < entries.Count; k++) if (IsLine(k) && entries[k].LinkText != null && (entries[k].GroupKey ?? "") == groupKey) return k;
            return -1;
        }

        bool IsHead(int k)
        {
            return entries[k].Row == null && entries[k].LineText == null;
        }

        bool IsLine(int k)
        {
            return entries[k].Row == null && entries[k].LineText != null;
        }

        bool IsOpenKey(string groupKey)
        {
            WatchGroup g;
            if (groupKey == null || !groups.TryGetValue(groupKey, out g)) return true;
            return WatchGroups.IsOpen(g, chosen);
        }

        public void ScrollToSelected()
        {
            if (selectedKey != null) ScrollTo(IndexOfKey(selectedKey));
        }

        // The keys stand on the chosen row, not on a header or a line the person moved to.
        public bool KeysOnRow
        {
            get { return curHead == null && curLine == null; }
        }

        // A part of the row is in the window now: the person has not scrolled away from it.
        public bool InSight(string key)
        {
            int k = key == null ? -1 : IndexOfKey(key);
            if (k < 0 || Map.Height(k) <= 0) return false;
            int top = Map.Top(k) - ScrollY;
            return top + Map.Height(k) > 0 && top < ClientSize.Height;
        }

        // ---------- open and fold ----------

        void FoldsDone()
        {
            Relay();
            if (FoldsChanged != null) FoldsChanged();
        }

        public void Toggle(string groupKey)
        {
            if (!groups.ContainsKey(groupKey)) return;
            chosen[groupKey] = !IsOpenKey(groupKey);
            FoldsDone();
        }

        // Opens a group, and scrolls to its header.
        public void OpenGroup(string key, bool scroll)
        {
            if (key == null || !groups.ContainsKey(key)) return;
            bool was = IsOpenKey(key);
            if (!was) { chosen[key] = true; FoldsDone(); }
            if (scroll)
            {
                int h = IndexOfHead(key);
                if (h >= 0) ScrollY = Map.Top(h);
            }
        }

        public void ExpandAll() { SetAll(true); }

        public void CollapseAll() { SetAll(false); }

        void SetAll(bool open)
        {
            foreach (string k in groups.Keys) chosen[k] = open;
            if (!open && selectedKey != null) { int i = IndexOfKey(selectedKey); if (i >= 0) curHead = entries[i].GroupKey; }
            FoldsDone();
        }

        // Opens a group and chooses its first failed item, or else its first item.
        public void SelectGroup(string key)
        {
            OpenGroup(key, true);
            int first = -1, failed = -1;
            for (int k = 0; k < entries.Count; k++)
            {
                if (entries[k].Row == null || entries[k].GroupKey != key) continue;
                if (first < 0) first = k;
                if (failed < 0 && entries[k].Row.Failed) failed = k;
            }
            int pick = failed >= 0 ? failed : first;
            if (pick >= 0) Choose(entries[pick].Row.Key);
        }

        public string PhaseOf(string key)
        {
            int k = IndexOfKey(key);
            return k < 0 ? null : entries[k].PhaseKey;
        }

        void Choose(string key)
        {
            curHead = null;
            curLine = null;
            if (key == selectedKey) { Invalidate(); return; }
            selectedKey = key;
            Invalidate();
            Safe.Run(delegate { if (SelectionChanged != null) SelectionChanged(key); });
        }

        // ---------- painting ----------

        protected override void PaintRow(Graphics g, int k, Rectangle r, bool hot)
        {
            Entry en = entries[k];
            if (IsHead(k)) { PaintHead(g, en, r, hot); return; }
            if (IsLine(k)) { PaintLine(g, en, r, hot); return; }
            WatchHead.ItemRow row = en.Row;
            bool sel = row.Key == selectedKey;
            Color fill = row.Failed ? V3Look.Tint(T, T.Card, T.ErrFg, 0.14f, 0.07f) : T.Card;
            // The step that runs now stands out a little, chosen or not.
            Color nowColor = V3Look.Watch(T, WatchHead.Running);
            if (row.Now) fill = Theme.Mix(fill, nowColor, T.IsDark ? 0.10f : 0.06f);
            if (sel) fill = Theme.Mix(fill, T.Accent, T.IsDark ? 0.14f : 0.08f);
            else if (hot) fill = Theme.Mix(fill, T.Hover, 0.7f);
            using (SolidBrush b = new SolidBrush(fill)) g.FillRectangle(b, r);
            using (Pen p = new Pen(T.Divider)) g.DrawLine(p, 0, r.Top, r.Width, r.Top);
            if (sel) using (SolidBrush b = new SolidBrush(T.Accent)) g.FillRectangle(b, 0, r.Top, Dpi.S(3), r.Height);
            else if (row.Now) using (SolidBrush b = new SolidBrush(Theme.Mix(fill, nowColor, 0.7f))) g.FillRectangle(b, 0, r.Top, Dpi.S(3), r.Height);
            if (compact) PaintCompact(g, row, r, fill);
            else PaintComfortable(g, row, r, fill);
            if (Focused && sel && curHead == null && curLine == null) PaintFocus(g, r);
        }

        // How far a row of a nested task sequence group is drawn in: three levels at most.
        static int IndentOf(int level)
        {
            return Math.Max(0, Math.Min(3, level)) * Dpi.S(18);
        }

        // A quiet line: the name of a nested group, or how many skipped steps are hidden with the link that shows them.
        void PaintLine(Graphics g, Entry en, Rectangle r, bool hot)
        {
            bool link = en.LinkText != null;
            Color fill = link && hot ? Theme.Mix(T.Card, T.Hover, 0.7f) : T.Card;
            using (SolidBrush b = new SolidBrush(fill)) g.FillRectangle(b, r);
            using (Pen p = new Pen(T.Divider)) g.DrawLine(p, 0, r.Top, r.Width, r.Top);
            Color soft = Theme.Readable(T.Text3, fill);
            int x = Dpi.S(16) + IndentOf(en.Indent), room = Math.Max(Dpi.S(40), r.Width - Dpi.S(16) - x);
            if (!link)
            {
                Draw.Text(g, Fit.Text(en.LineText, Fonts.SmallSemibold, room), Fonts.SmallSemibold, new Rectangle(x, r.Top, room, r.Height), soft, Draw.Line);
                return;
            }
            // The text ends in a space that is not measured, so the gap to the link is added by hand.
            string text = en.LineText + " \u00b7";
            int tw = Draw.Measure(text, Fonts.Small).Width + Dpi.S(5), lw = Draw.Measure(en.LinkText, Fonts.SmallSemibold).Width + 2;
            if (tw + lw > room) { text = ""; tw = 0; }
            if (tw > 0) Draw.Text(g, text, Fonts.Small, new Rectangle(x, r.Top, tw, r.Height), soft, Draw.Line);
            Draw.Text(g, Fit.Text(en.LinkText, Fonts.SmallSemibold, Math.Min(lw, room)), Fonts.SmallSemibold, new Rectangle(x + tw, r.Top, Math.Min(lw, room), r.Height), Theme.Readable(T.Accent, fill), Draw.Line);
            if (Focused && curLine != null && curLine == (en.GroupKey ?? "")) PaintFocus(g, r);
        }

        const TextFormatFlags Mid = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

        void PaintHead(Graphics g, Entry en, Rectangle r, bool hot)
        {
            WatchGroup grp = en.Group;
            bool open = IsOpenKey(en.GroupKey);
            Color fill = Theme.Mix(T.Card, T.CardAlt, 1f);
            if (hot) fill = Theme.Mix(fill, T.Hover, 0.7f);
            using (SolidBrush b = new SolidBrush(fill)) g.FillRectangle(b, r);
            using (Pen p = new Pen(T.Divider)) g.DrawLine(p, 0, r.Top, r.Width, r.Top);
            // The chevron: 10 px, down when open, right when folded.
            int cs = Dpi.S(10), cx = Dpi.S(16), cy = r.Top + r.Height / 2;
            using (Pen p = new Pen(T.Text2, 1.8f))
            {
                p.StartCap = System.Drawing.Drawing2D.LineCap.Round;
                p.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                p.LineJoin = System.Drawing.Drawing2D.LineJoin.Round;
                if (open) g.DrawLines(p, new PointF[] { new PointF(cx, cy - cs / 4f), new PointF(cx + cs / 2f, cy + cs / 4f), new PointF(cx + cs, cy - cs / 4f) });
                else g.DrawLines(p, new PointF[] { new PointF(cx + cs / 4f, cy - cs / 2f), new PointF(cx + cs * 3 / 4f, cy), new PointF(cx + cs / 4f, cy + cs / 2f) });
            }
            int nx = cx + cs + Dpi.S(12);
            bool quiet = grp != null && grp.Quiet;
            // A task sequence group whose turn has not come keeps a name that reads well; its count is the quiet part.
            Color nameColor = quiet ? (grp.Ts ? T.Text2 : T.Text3) : grp != null && (grp.Running || grp.Current) ? (grp.Bad ? T.ErrFg : T.Accent) : T.Text;
            string line = en.PhaseLine ?? "";
            Color lineColor = quiet ? T.Text3 : grp != null && grp.Finished ? T.OkFg : grp != null && grp.Bad ? T.ErrFg : T.Text3;
            int lw = Draw.Measure(line, Fonts.Small).Width + 2;
            int nw = Draw.Measure(en.Phase, Fonts.UiSemibold).Width;
            int room = r.Width - Dpi.S(16) - nx;
            bool lineFits = lw + Dpi.S(16) + nw <= room;
            int nameW = lineFits ? nw + 2 : room;
            Draw.Text(g, Fit.Text(en.Phase, Fonts.UiSemibold, Math.Max(Dpi.S(20), nameW)), Fonts.UiSemibold, new Rectangle(nx, r.Top, Math.Max(Dpi.S(20), nameW), r.Height), nameColor, Draw.Line);
            if (lineFits) Draw.Text(g, line, Fonts.Small, new Rectangle(r.Width - Dpi.S(16) - lw, r.Top, lw, r.Height), lineColor, Draw.Line | TextFormatFlags.Right);
            if (Focused && curHead != null && curHead == en.GroupKey) PaintFocus(g, r);
        }

        void PaintComfortable(Graphics g, WatchHead.ItemRow row, Rectangle r, Color fill)
        {
            Color soft = Theme.Readable(T.Text3, fill), plain = Theme.Readable(T.Text2, fill);
            int top = r.Top, h = r.Height;
            int ts = Dpi.S(32), x = Dpi.S(16) + IndentOf(row.Indent);
            RectangleF tile = new RectangleF(x, top + (h - ts) / 2f, ts, ts);
            Shapes.Fill(g, tile, Dpi.S(8), Theme.Mix(T.Card, T.Text3, 0.18f));
            Draw.Text(g, row.Icon, Fonts.SmallSemibold, Rectangle.Round(tile), T.Text3, Mid);
            int right = r.Width - Dpi.S(16);
            int tw = Dpi.S(68);
            Draw.Text(g, row.Time, Fonts.Ui, new Rectangle(right - tw, top, tw, h), plain, Draw.Line | TextFormatFlags.Right);
            right -= tw + Dpi.S(12);
            Color cc = V3Look.Watch(T, row.Level);
            int cw = Draw.Measure(row.Chip, Fonts.SmallSemibold).Width + Dpi.S(20);
            if (r.Width > Dpi.S(380))
            {
                RectangleF chip = new RectangleF(right - cw, top + (h - Dpi.S(24)) / 2f, cw, Dpi.S(24));
                // The chip of the step that runs now is filled, so it is found at a glance.
                Shapes.Fill(g, chip, Dpi.S(12), row.Now ? cc : Theme.Mix(T.Card, cc, T.IsDark ? 0.22f : 0.14f));
                Draw.Text(g, row.Chip, Fonts.SmallSemibold, Rectangle.Round(chip), row.Now ? Theme.Readable(T.Card, cc) : cc, Mid);
                right -= cw + Dpi.S(12);
            }
            int nx = x + ts + Dpi.S(12), nwid = Math.Max(Dpi.S(40), right - nx);
            int ny = top + (h - Fonts.UiSemibold.Height - Fonts.Small.Height - Dpi.S(2)) / 2;
            // A row with nothing to say under its name has the name in the middle.
            if (string.IsNullOrEmpty(row.Sub)) ny = top + (h - Fonts.UiSemibold.Height) / 2;
            int nameShown = nwid;
            if (!string.IsNullOrEmpty(row.Tag))
            {
                // A small pill after the name: "after setup".
                int pw = Draw.Measure(row.Tag, Fonts.Small).Width + Dpi.S(14), ph = Dpi.S(16), gap = Dpi.S(8);
                int nameW = Draw.Measure(row.Name, Fonts.UiSemibold).Width + 2;
                if (nameW + gap + pw <= nwid)
                {
                    RectangleF pill = new RectangleF(nx + nameW + gap, ny + (Fonts.UiSemibold.Height - ph) / 2f, pw, ph);
                    Shapes.Fill(g, pill, Dpi.S(8), Theme.Mix(T.Card, T.Text3, 0.12f));
                    Draw.Text(g, row.Tag, Fonts.Small, Rectangle.Round(pill), T.Text3, Mid);
                    nameShown = nameW;
                }
            }
            Draw.Text(g, Fit.Text(row.Name, Fonts.UiSemibold, nameShown), Fonts.UiSemibold, new Rectangle(nx, ny, nameShown, Fonts.UiSemibold.Height), row.Quiet ? plain : T.Text, Draw.Line);
            Draw.Text(g, Fit.Text(row.Sub, Fonts.Small, nwid), Fonts.Small, new Rectangle(nx, ny + Fonts.UiSemibold.Height + Dpi.S(2), nwid, Fonts.Small.Height + 2), soft, Draw.Line);
        }

        // One line: tile, "name . what it is", chip, time.
        void PaintCompact(Graphics g, WatchHead.ItemRow row, Rectangle r, Color fill)
        {
            Color soft = Theme.Readable(T.Text3, fill), plain = Theme.Readable(T.Text2, fill);
            int top = r.Top, h = r.Height;
            int x = Dpi.S(16) + IndentOf(row.Indent), tw = Dpi.S(38), th = Dpi.S(20);
            RectangleF tile = new RectangleF(x, top + (h - th) / 2f, tw, th);
            Shapes.Fill(g, tile, Dpi.S(6), Theme.Mix(T.Card, T.Text3, 0.18f));
            Draw.Text(g, row.Icon, Fonts.Small, Rectangle.Round(tile), T.Text3, Mid);
            int right = r.Width - Dpi.S(16);
            int timeW = Dpi.S(60);
            Draw.Text(g, row.Time, Fonts.Ui, new Rectangle(right - timeW, top, timeW, h), plain, Draw.Line | TextFormatFlags.Right);
            right -= timeW + Dpi.S(10);
            Color cc = V3Look.Watch(T, row.Level);
            int cw = Draw.Measure(row.Chip, Fonts.SmallSemibold).Width + Dpi.S(16);
            if (r.Width > Dpi.S(380))
            {
                int chh = Dpi.S(20);
                RectangleF chip = new RectangleF(right - cw, top + (h - chh) / 2f, cw, chh);
                Shapes.Fill(g, chip, chh / 2f, row.Now ? cc : Theme.Mix(T.Card, cc, T.IsDark ? 0.22f : 0.14f));
                Draw.Text(g, row.Chip, Fonts.SmallSemibold, Rectangle.Round(chip), row.Now ? Theme.Readable(T.Card, cc) : cc, Mid);
                right -= cw + Dpi.S(10);
            }
            int nx = x + tw + Dpi.S(10), room = Math.Max(Dpi.S(40), right - nx);
            int nameW = Draw.Measure(row.Name, Fonts.Ui).Width + 2;
            Color nameColor = row.Quiet ? plain : T.Text;
            if (nameW >= room)
            {
                Draw.Text(g, Fit.Text(row.Name, Fonts.Ui, room), Fonts.Ui, new Rectangle(nx, top, room, h), nameColor, Draw.Line);
                return;
            }
            Draw.Text(g, row.Name, Fonts.Ui, new Rectangle(nx, top, nameW, h), nameColor, Draw.Line);
            string meta = string.IsNullOrEmpty(row.Tag) ? row.Sub : string.IsNullOrEmpty(row.Sub) ? row.Tag : row.Tag + " \u00b7 " + row.Sub;
            if (!string.IsNullOrEmpty(meta))
                Draw.Text(g, Fit.Text("\u00b7 " + meta, Fonts.Small, room - nameW - Dpi.S(4)), Fonts.Small, new Rectangle(nx + nameW + Dpi.S(4), top, room - nameW - Dpi.S(4), h), soft, Draw.Line);
        }

        protected override void Press(int k)
        {
            string key = entries[k].GroupKey;
            if (IsLine(k))
            {
                // Only a line with a link does something.
                if (entries[k].LinkText == null) return;
                curLine = key ?? "";
                curHead = null;
                if (LinkClicked != null) LinkClicked();
                return;
            }
            if (IsHead(k)) { curHead = key; curLine = null; Toggle(key); }
            else Choose(entries[k].Row.Key);
            SayFocus();
        }

        // The entry the keys work from: the header with the cursor, else the chosen row.
        protected override int CursorRow
        {
            get
            {
                if (curLine != null) return IndexOfLink(curLine);
                if (curHead != null) return IndexOfHead(curHead);
                return selectedKey == null ? -1 : IndexOfKey(selectedKey);
            }
        }

        void GoTo(int k)
        {
            if (k < 0 || k >= entries.Count) return;
            if (IsLine(k)) { curLine = entries[k].GroupKey ?? ""; curHead = null; Invalidate(); ScrollTo(k); }
            else if (IsHead(k)) { curHead = entries[k].GroupKey; curLine = null; Invalidate(); ScrollTo(k); }
            else { Choose(entries[k].Row.Key); ScrollTo(k); }
            SayFocus();
        }

        // The next row the keys can stand on: the name of a nested group is only words, so the keys pass it.
        int Step(int k, int dir)
        {
            int t = Map.Next(k, dir);
            while (t >= 0 && IsLine(t) && entries[t].LinkText == null) t = Map.Next(t, dir);
            return t;
        }

        // Up and Down skip the rows of a folded group.
        protected override void Key(KeyEventArgs e)
        {
            int cur = CursorRow;
            switch (e.KeyCode)
            {
                case Keys.Up: case Keys.Down: case Keys.PageUp: case Keys.PageDown:
                    {
                        e.Handled = true;
                        int dir = e.KeyCode == Keys.Up || e.KeyCode == Keys.PageUp ? -1 : 1;
                        int n = e.KeyCode == Keys.PageUp || e.KeyCode == Keys.PageDown ? 8 : 1;
                        int k = cur;
                        if (k < 0) { k = Step(-1, 1); n--; }
                        for (int s = 0; s < n && k >= 0; s++) { int t = Step(k, dir); if (t < 0) break; k = t; }
                        GoTo(k);
                        break;
                    }
                case Keys.Home: e.Handled = true; GoTo(Step(-1, 1)); break;
                case Keys.End: e.Handled = true; GoTo(Step(entries.Count, -1)); break;
                case Keys.Left:
                    e.Handled = true;
                    if (cur < 0) break;
                    if (!IsHead(cur)) { GoTo(IndexOfHead(entries[cur].GroupKey)); break; }
                    if (IsOpenKey(entries[cur].GroupKey)) Toggle(entries[cur].GroupKey);
                    break;
                case Keys.Right:
                    e.Handled = true;
                    if (cur < 0 || !IsHead(cur)) break;
                    if (!IsOpenKey(entries[cur].GroupKey)) Toggle(entries[cur].GroupKey);
                    else { int t = Step(cur, 1); if (t >= 0 && !IsHead(t)) GoTo(t); }
                    break;
                case Keys.Enter: case Keys.Space:
                    e.Handled = true;
                    if (cur >= 0 && IsLine(cur)) { if (LinkClicked != null) LinkClicked(); }
                    else if (cur >= 0 && IsHead(cur)) Toggle(entries[cur].GroupKey);
                    break;
            }
        }
    }

    // What happened and what to do for the item chosen in the list, and the buttons for it.
    public sealed class V3ItemDetails : FlatControl
    {
        public readonly FlatButton bCopy = new FlatButton("Copy details", Glyphs.Copy);
        public readonly FlatButton bIntune = new FlatButton("Open in Intune", Glyphs.Export);
        public readonly FlatButton bLog = new FlatButton("Show log lines", Glyphs.Log);
        WatchHead.Explain info;
        public string EmptyText = "Choose an item to see what happened.";
        public event Action FoldToggled;
        bool folded, intuneOn, logOn, overChevron;
        readonly ToolTip tip = new ToolTip();
        public bool Folded
        {
            get { return folded; }
            set
            {
                if (folded == value) return;
                folded = value;
                UpdateButtons();
                tip.SetToolTip(this, folded ? "Show details" : "Hide details");
                AccessibleDescription = folded ? "Details are hidden" : null;
                Relay();
                Invalidate();
            }
        }
        public static int FoldedWidth { get { return Dpi.S(40); } }
        List<ItemFact> facts;
        public List<ItemFact> Facts { get { return facts; } }
        public void Set(WatchHead.Explain e, List<ItemFact> f, bool intune, bool log)
        {
            facts = f;
            Set(e, intune, log);
        }

        public V3ItemDetails()
        {
            // Tab reaches the panel; Enter or Space folds or shows it, like a click on the chevron.
            TabStop = true;
            AccessibleRole = AccessibleRole.Grouping;
            AccessibleName = "Item details";
            tip.SetToolTip(this, "Hide details");
            foreach (FlatButton b in new FlatButton[] { bCopy, bIntune, bLog })
            {
                b.Compact = true;
                b.Outline = true;
                b.AutoWidth();
                Controls.Add(b);
            }
        }

        public override void ApplyTheme(Theme t)
        {
            base.ApplyTheme(t);
            foreach (FlatButton b in new FlatButton[] { bCopy, bIntune, bLog }) b.ApplyTheme(t);
        }

        public WatchHead.Explain Info { get { return info; } }

        void UpdateButtons()
        {
            bool on = info != null && !folded;
            bCopy.Visible = on;
            bIntune.Visible = on && intuneOn;
            bLog.Visible = on;
            bLog.Enabled = logOn;
        }

        public void Set(WatchHead.Explain e, bool intune, bool log)
        {
            if (e == null || info == null || e.Title != info.Title || e.Where != info.Where) scroll = 0;
            info = e;
            intuneOn = intune;
            logOn = log;
            UpdateButtons();
            AccessibleName = e == null ? "Item details" : "Item details: " + e.Title;
            Relay();
            Invalidate();
        }

        static int Pad { get { return Dpi.S(18); } }
        static int ChevSize { get { return Dpi.S(28); } }
        static int LabelW { get { return Dpi.S(96); } }
        static int FactRow { get { return Dpi.S(22); } }

        // The title and the top line leave room for the fold chevron.
        static int HeadW(int inner) { return inner - ChevSize - Dpi.S(6); }

        // A finished item with no finding says only "It finished in 2 min.": the facts say it better, so the box is left out.
        string WhatShown()
        {
            if (info == null || string.IsNullOrEmpty(info.What)) return null;
            bool plain = info.What.StartsWith("It finished", StringComparison.Ordinal) && info.What.EndsWith(".", StringComparison.Ordinal) && !info.Bad && string.IsNullOrEmpty(info.Todo);
            if (plain && facts != null && facts.Count > 0) return null;
            return info.What;
        }

        // When the card is shorter than its text (a small window) nothing is left out: the title and the buttons stay, what
        // happened and what to do come first, the facts after them, and the part between scrolls.
        bool Tight
        {
            get { return info != null && !folded && Height > 0 && Width > 0 && Measure(Width) > Height; }
        }

        int scroll;

        int HeadH(int inner)
        {
            return Pad + Fonts.Small.Height + Dpi.S(4) + Draw.WrapHeight(info.Title, OvFonts.Section, HeadW(inner)) + Dpi.S(14);
        }

        // The text between the title and the buttons.
        int BodyH(int inner)
        {
            int a = BoxH("", WhatShown(), inner), b = BoxH("", info.Todo, inner);
            return FactsH(inner) + a + (a > 0 ? Dpi.S(14) : 0) + b + (b > 0 ? Dpi.S(14) : 0);
        }

        // The rows the buttons take in this width.
        int ButtonRows(int width)
        {
            int x = Pad, rows = 1;
            foreach (FlatButton bt in new FlatButton[] { bCopy, bIntune, bLog })
            {
                if (bt == bIntune && !intuneOn) continue;
                if (x + bt.Width > width - Pad && x > Pad) { x = Pad; rows++; }
                x += bt.Width + Dpi.S(8);
            }
            return rows;
        }

        int ButtonsH(int width)
        {
            int rows = ButtonRows(width);
            return rows * Dpi.S(40) + (rows - 1) * Dpi.S(8);
        }

        // The part that scrolls in a card that is too short.
        Rectangle Body()
        {
            int top = HeadH(Width - Pad * 2), bottom = Height - ButtonsH(Width) - Dpi.S(20);
            return new Rectangle(0, top, Width, Math.Max(0, bottom - top));
        }

        int ScrollMax
        {
            get { return Tight ? Math.Max(0, BodyH(Width - Pad * 2) - Dpi.S(14) - Body().Height) : 0; }
        }

        int Body0() { return info == null || folded ? 0 : Math.Max(Dpi.S(32), Body().Height - Dpi.S(32)); }

        void ScrollBy(int d)
        {
            int to = Math.Max(0, Math.Min(ScrollMax, scroll + d));
            if (to == scroll) return;
            scroll = to;
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (ScrollMax <= 0) return;
            HandledMouseEventArgs h = e as HandledMouseEventArgs;
            if (h != null) h.Handled = true;
            ScrollBy(-Math.Sign(e.Delta) * Dpi.S(48));
        }

        int BoxH(string label, string text, int w)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            return Dpi.S(14) * 2 + Fonts.SmallSemibold.Height + Dpi.S(6) + Draw.WrapHeight(text, Fonts.Ui, w - Dpi.S(28));
        }

        int FactH(ItemFact f, int inner)
        {
            return Math.Max(FactRow, Draw.WrapHeight(f.Value, Fonts.Ui, inner - LabelW) + Dpi.S(4));
        }

        int FactsH(int inner)
        {
            if (facts == null || facts.Count == 0) return 0;
            int h = 0;
            for (int n = 0; n < facts.Count && n < ItemFacts.MaxRows; n++) h += FactH(facts[n], inner);
            return h + Dpi.S(14);
        }

        bool Rail(int width) { return folded && width < Dpi.S(100); }

        public int Measure(int width)
        {
            if (folded) return Rail(width) ? Dpi.S(160) : FoldedWidth;
            if (info == null) return Dpi.S(120);
            int inner = width - Pad * 2;
            return HeadH(inner) + BodyH(inner) + ButtonsH(width) + Pad;
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            Relay();
        }

        void Relay()
        {
            if (info == null || Width <= 0 || folded) return;
            int inner = Width - Pad * 2;
            foreach (FlatButton bt in new FlatButton[] { bCopy, bIntune, bLog }) bt.AutoWidth();
            int y = HeadH(inner) + BodyH(inner);
            int x = Pad, bh = Dpi.S(40), gap = Dpi.S(8);
            // A card shorter than its text keeps the buttons in view, at the bottom.
            if (Height > 0 && y + ButtonsH(Width) + Dpi.S(10) > Height) y = Math.Max(0, Height - ButtonsH(Width) - Dpi.S(10));
            scroll = Math.Max(0, Math.Min(scroll, ScrollMax));
            foreach (FlatButton bt in new FlatButton[] { bCopy, bIntune, bLog })
            {
                if (!bt.Visible) continue;
                bt.AutoWidth();
                if (x + bt.Width > Width - Pad && x > Pad) { x = Pad; y += bh + gap; }
                bt.SetBounds(x, y, bt.Width, bh);
                x += bt.Width + gap;
            }
        }

        Rectangle ChevRect()
        {
            if (Rail(Width)) return new Rectangle((Width - ChevSize) / 2, Dpi.S(8), ChevSize, ChevSize);
            if (folded) return new Rectangle(Width - ChevSize - Dpi.S(8), (Height - ChevSize) / 2, ChevSize, ChevSize);
            return new Rectangle(Width - ChevSize - Dpi.S(10), Dpi.S(10), ChevSize, ChevSize);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool over = folded || ChevRect().Contains(e.Location);
            if (over != overChevron) { overChevron = over; Cursor = over ? Cursors.Hand : Cursors.Default; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            overChevron = false;
            Cursor = Cursors.Default;
            base.OnMouseLeave(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left && (folded || ChevRect().Contains(e.Location)) && FoldToggled != null) FoldToggled();
        }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys k = keyData & Keys.KeyCode;
            return k == Keys.Enter || k == Keys.Space || k == Keys.Up || k == Keys.Down || k == Keys.PageUp || k == Keys.PageDown || k == Keys.Home || k == Keys.End || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            int by = e.KeyCode == Keys.Down ? Dpi.S(32) : e.KeyCode == Keys.Up ? -Dpi.S(32) : e.KeyCode == Keys.PageDown ? Body0() : e.KeyCode == Keys.PageUp ? -Body0() : e.KeyCode == Keys.End ? 100000 : e.KeyCode == Keys.Home ? -100000 : 0;
            if (by != 0) { e.Handled = true; ScrollBy(by); return; }
            if ((e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) && FoldToggled != null) { e.Handled = true; FoldToggled(); }
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        void PaintChevron(Graphics g, bool pointLeft)
        {
            Rectangle r = ChevRect();
            if (overChevron) Shapes.Fill(g, new RectangleF(r.X, r.Y, r.Width, r.Height), Dpi.S(8), T.CardAlt);
            if (Focused) Shapes.Stroke(g, new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), Dpi.S(8), T.Accent, 1.5f);
            System.Drawing.Drawing2D.SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            int cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, d = Dpi.S(5), h = Dpi.S(5);
            Point[] pts = pointLeft
                ? new Point[] { new Point(cx + d / 2 + 1, cy - h), new Point(cx - d / 2 - 1, cy), new Point(cx + d / 2 + 1, cy + h) }
                : new Point[] { new Point(cx - d / 2 - 1, cy - h), new Point(cx + d / 2 + 1, cy), new Point(cx - d / 2 - 1, cy + h) };
            using (Pen p = new Pen(T.Text2, Math.Max(1.5f, Dpi.S(2) * 0.8f))) { p.StartCap = System.Drawing.Drawing2D.LineCap.Round; p.EndCap = System.Drawing.Drawing2D.LineCap.Round; p.LineJoin = System.Drawing.Drawing2D.LineJoin.Round; g.DrawLines(p, pts); }
            g.SmoothingMode = old;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Bg);
            V3Look.Card(g, new Rectangle(0, 0, Width, Height), T, T.Card, T.Divider);
            if (folded)
            {
                PaintChevron(g, true);
                if (Rail(Width))
                {
                    System.Drawing.Drawing2D.GraphicsState st = g.Save();
                    g.TranslateTransform(Width / 2 + Fonts.Small.Height / 2, ChevRect().Bottom + Dpi.S(12));
                    g.RotateTransform(90);
                    Draw.Text(g, "Details", Fonts.SmallSemibold, new Rectangle(0, 0, Math.Max(10, Height - ChevRect().Bottom - Dpi.S(24)), Fonts.Small.Height + 2), T.Text3, Draw.Line);
                    g.Restore(st);
                }
                else Draw.Text(g, "Details", Fonts.SmallSemibold, new Rectangle(Pad, (Height - Fonts.Small.Height) / 2, Width - Pad - ChevSize - Dpi.S(16), Fonts.Small.Height + 2), T.Text3, Draw.Line);
                return;
            }
            if (info == null)
            {
                Draw.Text(g, EmptyText, Fonts.Ui, new Rectangle(Pad, Pad, Width - Pad * 2 - ChevSize - Dpi.S(6), Fonts.Ui.Height * 2), T.Text3, Draw.Wrap);
                PaintChevron(g, false);
                return;
            }
            PaintChevron(g, false);
            int inner = Width - Pad * 2, y = Pad;
            int hw = HeadW(inner);
            Draw.Text(g, info.Where, Fonts.Small, new Rectangle(Pad, y, hw, Fonts.Small.Height + 2), T.Text3, Draw.Line);
            y += Fonts.Small.Height + Dpi.S(4);
            int th = Draw.WrapHeight(info.Title, OvFonts.Section, hw);
            Draw.Text(g, info.Title, OvFonts.Section, new Rectangle(Pad, y, hw, th), T.Text, Draw.Wrap);
            y += th + Dpi.S(14);
            if (!Tight)
            {
                y = PaintFacts(g, y, inner);
                PaintBoxes(g, y, inner);
                return;
            }
            Rectangle body = Body();
            System.Drawing.Drawing2D.GraphicsState all = g.Save();
            g.SetClip(body);
            y = PaintBoxes(g, body.Top - scroll, inner);
            PaintFacts(g, y, inner);
            g.Restore(all);
            int max = ScrollMax;
            if (max <= 0) return;
            // A thin bar says that there is more, and how far down it is.
            int track = body.Height, thumb = Math.Max(Dpi.S(24), track * track / (track + max));
            Shapes.Fill(g, new RectangleF(Width - Dpi.S(9), body.Top + (track - thumb) * (scroll / (float)max), Dpi.S(4), thumb), Dpi.S(2), Theme.Mix(T.Card, T.Text3, 0.5f));
            using (Pen p = new Pen(T.Divider)) g.DrawLine(p, Pad, body.Bottom, Width - Pad, body.Bottom);
        }

        int PaintBoxes(Graphics g, int y, int inner)
        {
            y = Box(g, y, inner, "WHAT HAPPENED", WhatShown(), info.Bad ? T.ErrFg : T.Text3, info.Bad ? V3Look.Tint(T, T.Card, T.ErrFg, 0.20f, 0.10f) : T.CardAlt);
            return Box(g, y, inner, "WHAT TO DO", info.Todo, T.OkFg, T.CardAlt);
        }

        int PaintFacts(Graphics g, int y, int inner)
        {
            if (facts == null || facts.Count == 0) return y;
            for (int n = 0; n < facts.Count && n < ItemFacts.MaxRows; n++)
            {
                ItemFact f = facts[n];
                int h = FactH(f, inner);
                Draw.Text(g, f.Label, Fonts.Small, new Rectangle(Pad, y + Dpi.S(2), LabelW - Dpi.S(6), Fonts.Small.Height + 2), T.Text3, Draw.Line);
                Draw.Text(g, f.Value, Fonts.Ui, new Rectangle(Pad + LabelW, y, inner - LabelW, h), T.Text, Draw.Wrap);
                y += h;
            }
            return y + Dpi.S(14);
        }

        int Box(Graphics g, int y, int inner, string label, string text, Color labelColor, Color fill)
        {
            int h = BoxH(label, text, inner);
            if (h == 0) return y;
            RectangleF r = new RectangleF(Pad, y, inner, h);
            Shapes.Fill(g, r, Dpi.S(10), fill);
            Draw.Text(g, label, Fonts.SmallSemibold, new Rectangle(Pad + Dpi.S(14), y + Dpi.S(14), inner - Dpi.S(28), Fonts.SmallSemibold.Height + 2), labelColor, Draw.Line);
            Draw.Text(g, text, Fonts.Ui, new Rectangle(Pad + Dpi.S(14), y + Dpi.S(14) + Fonts.SmallSemibold.Height + Dpi.S(6), inner - Dpi.S(28), h - Dpi.S(28) - Fonts.SmallSemibold.Height - Dpi.S(6)), T.Text, Draw.Wrap);
            return y + h + Dpi.S(14);
        }
    }
}
