namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Globalization;
    using System.Threading;
    using System.Windows.Forms;

    // What the Mobile page needs from the window: the sign-in of the customer and the calls it makes. One host for both
    // layouts. A call that is null does nothing.
    public sealed class MobileHost
    {
        // The customer in use ("" when none).
        public Func<string> Customer;
        // True when an Intune sign-in of the customer is there.
        public Func<bool> SignedIn;
        // True when that sign-in is known to lack the permissions of the Mobile page.
        public Func<bool> ConsentMissing;
        // The source to read the phones from, or null when there is none (the page then says why: NoSourceText).
        public Func<IMobileSource> Source;
        public Func<string> NoSourceText;
        // Sign in, or sign in again: adds the mobile permissions to the sign-in. Raises Signed when it worked.
        public Action SignIn;
        // The message for the administrator, and the request for a role.
        public Func<string> AdminMessage, RoleRequest;
        // Opens Intune on a phone (the id of the managed device), or on the list of devices when null.
        public Action<string> OpenIntune;
        public Action<string> Copy;
        public Action<string> Status;
        // The time until which Graph asked every reader to wait (the gate), or MinValue.
        public Func<DateTime> ThrottledUntilUtc;
        // Made-up phones for pictures and demos: no network, the reads run on the window thread.
        public bool Demo;
    }

    // The phones list: group headers that open and fold, and rows of two lines or one.
    sealed class MobileListView : Panel, IThemed
    {
        sealed class Canvas : FlatControl
        {
            public MobileListView Owner;

            public Canvas()
            {
                TabStop = true;
                AccessibleRole = AccessibleRole.List;
                AccessibleName = "Phones and tablets";
            }

            public Theme Th { get { return T; } }
            public bool Focus2 { get { return Focused; } }

            protected override void OnPaint(PaintEventArgs e) { Owner.PaintAll(e.Graphics, e.ClipRectangle, this); }
            protected override void OnMouseMove(MouseEventArgs e) { Owner.HoverAt(e.Location, this); base.OnMouseMove(e); }
            protected override void OnMouseLeave(EventArgs e) { Owner.HoverEnd(this); base.OnMouseLeave(e); }
            protected override void OnMouseClick(MouseEventArgs e) { base.OnMouseClick(e); if (e.Button == MouseButtons.Left) Owner.ClickAt(e.Location); }
            protected override bool IsInputKey(Keys k) { return Owner.InputKey(k) || base.IsInputKey(k); }
            protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); Owner.Key(e); }
            protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
            protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        }

        readonly Canvas canvas = new Canvas();
        List<MobileLine> entries = new List<MobileLine>();
        readonly List<int> tops = new List<int>();
        readonly List<int> heights = new List<int>();
        string selectedId;
        MobileGroup? curHead;
        int hoverIndex = -1;
        bool compact;
        Theme theme = Theme.Light();
        public string EmptyText = "No phones match.";
        public event Action<string> SelectionChanged;
        public event Action<MobileGroup> HeaderClicked;

        public MobileListView()
        {
            AutoScroll = true;
            DoubleBuffered = true;
            canvas.Owner = this;
            canvas.Dock = DockStyle.Top;
            Controls.Add(canvas);
            ThemedScroll.Attach(this, delegate { return theme; });
            Resize += delegate { Relay(); };
        }

        public bool Compact
        {
            get { return compact; }
            set
            {
                if (value == compact) return;
                compact = value;
                RelayKeep();
                canvas.Invalidate();
            }
        }

        int HeadH { get { return Dpi.S(RowSizes.NewHead(compact)); } }
        int RowH { get { return Dpi.S(compact ? 34 : 62); } }

        public string SelectedId { get { return selectedId; } }

        public void FocusList() { canvas.Focus(); }

        public void SetEntries(List<MobileLine> l, string select)
        {
            entries = l ?? new List<MobileLine>();
            selectedId = select;
            if (curHead.HasValue && IndexOfHead(curHead.Value) < 0) curHead = null;
            RelayKeep();
            canvas.Invalidate();
        }

        public void Select(string id, bool scroll)
        {
            selectedId = id;
            curHead = null;
            canvas.Invalidate();
            if (scroll && id != null) ScrollTo(IndexOfRow(id));
        }

        int IndexOfRow(string id)
        {
            for (int k = 0; k < entries.Count; k++) if (!entries[k].IsHeader && entries[k].Row.Id == id) return k;
            return -1;
        }

        int IndexOfHead(MobileGroup g)
        {
            for (int k = 0; k < entries.Count; k++) if (entries[k].IsHeader && entries[k].Group == g) return k;
            return -1;
        }

        int Total()
        {
            int y = 0;
            tops.Clear();
            heights.Clear();
            foreach (MobileLine e in entries)
            {
                int h = e.IsHeader ? HeadH : RowH;
                tops.Add(y);
                heights.Add(h);
                y += h;
            }
            return y;
        }

        void Relay()
        {
            int total = Total();
            canvas.Height = Math.Max(total, 1);
            AutoScrollMinSize = new Size(0, total);
            PerformLayout();
        }

        void RelayKeep()
        {
            int y = -AutoScrollPosition.Y;
            Relay();
            if (y > 0) AutoScrollPosition = new Point(0, y);
        }

        void ScrollTo(int k)
        {
            if (k < 0 || k >= tops.Count) return;
            int top = tops[k], h = heights[k];
            int view = ClientSize.Height, y = -AutoScrollPosition.Y;
            if (top >= y && top + h <= y + view) return;
            AutoScrollPosition = new Point(0, Math.Max(0, top - (view - h) / 2));
        }

        public void ApplyTheme(Theme t)
        {
            theme = t;
            BackColor = t.Card;
            canvas.ApplyTheme(t);
            Invalidate(true);
        }

        // ---------- painting ----------

        const TextFormatFlags Mid = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

        static Color Tone(Theme T, MobileGroup g)
        {
            return g == MobileGroup.Attention ? T.ErrFg : g == MobileGroup.Waiting ? T.WarnFg : g == MobileGroup.Healthy ? T.OkFg : T.Text3;
        }

        // A phone that was only partly read has a neutral mark, not the green one.
        static Color Tone(Theme T, MobileRow row)
        {
            return row.Verdict.Partial ? T.Text3 : Tone(T, row.Group);
        }

        static string Symbol(MobileRow row)
        {
            return row.Verdict.Partial ? "?" : Symbol(row.Group);
        }

        void PaintAll(Graphics g, Rectangle clip, Canvas c)
        {
            Theme T = c.Th;
            g.Clear(T.Card);
            if (entries.Count == 0)
            {
                Draw.Text(g, EmptyText, Fonts.Ui, new Rectangle(Dpi.S(16), Dpi.S(16), c.Width - Dpi.S(32), Fonts.Ui.Height + 2), T.Text3, Draw.Line);
                return;
            }
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            for (int k = 0; k < entries.Count; k++)
            {
                int top = tops[k], h = heights[k];
                if (top + h < clip.Top) continue;
                if (top > clip.Bottom) break;
                MobileLine en = entries[k];
                Rectangle r = new Rectangle(0, top, c.Width, h);
                if (en.IsHeader) { PaintHead(g, T, c, en, k, r); continue; }
                MobileRow row = en.Row;
                bool sel = row.Id == selectedId;
                Color fill = row.Group == MobileGroup.Attention ? V3Look.Tint(T, T.Card, T.ErrFg, 0.14f, 0.07f) : T.Card;
                if (sel) fill = Theme.Mix(fill, T.Accent, T.IsDark ? 0.14f : 0.08f);
                else if (k == hoverIndex) fill = Theme.Mix(fill, T.Hover, 0.7f);
                using (SolidBrush b = new SolidBrush(fill)) g.FillRectangle(b, r);
                using (Pen p = new Pen(T.Divider)) g.DrawLine(p, 0, top, r.Width, top);
                if (sel) using (SolidBrush b = new SolidBrush(T.Accent)) g.FillRectangle(b, 0, top, Dpi.S(3), h);
                if (compact) PaintCompact(g, T, row, r);
                else PaintComfortable(g, T, row, r);
                if (c.Focus2 && sel && !curHead.HasValue) using (Pen p = new Pen(T.Accent, 2f)) g.DrawRectangle(p, 1, top + 1, r.Width - 3, h - 3);
            }
        }

        void PaintHead(Graphics g, Theme T, Canvas c, MobileLine en, int k, Rectangle r)
        {
            Color fill = T.CardAlt;
            if (k == hoverIndex) fill = Theme.Mix(fill, T.Hover, 0.7f);
            using (SolidBrush b = new SolidBrush(fill)) g.FillRectangle(b, r);
            using (Pen p = new Pen(T.Divider)) g.DrawLine(p, 0, r.Top, r.Width, r.Top);
            int cs = Dpi.S(10), cx = Dpi.S(16), cy = r.Top + r.Height / 2;
            using (Pen p = new Pen(T.Text2, 1.8f))
            {
                p.StartCap = p.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                p.LineJoin = System.Drawing.Drawing2D.LineJoin.Round;
                if (en.Open) g.DrawLines(p, new PointF[] { new PointF(cx, cy - cs / 4f), new PointF(cx + cs / 2f, cy + cs / 4f), new PointF(cx + cs, cy - cs / 4f) });
                else g.DrawLines(p, new PointF[] { new PointF(cx + cs / 4f, cy - cs / 2f), new PointF(cx + cs * 3 / 4f, cy), new PointF(cx + cs / 4f, cy + cs / 2f) });
            }
            int nx = cx + cs + Dpi.S(12);
            Color nameColor = en.Group == MobileGroup.Attention ? T.ErrFg : en.Group == MobileGroup.Quiet ? T.Text2 : T.Text;
            string title = en.Title + " (" + en.Count.ToString("N0", CultureInfo.InvariantCulture) + ")";
            int tw = Draw.Measure(title, Fonts.UiSemibold).Width + 2;
            int lw = en.Line.Length > 0 ? Draw.Measure(en.Line, Fonts.Small).Width + 2 : 0;
            int room = r.Width - Dpi.S(16) - nx;
            bool lineFits = lw > 0 && tw + Dpi.S(16) + lw <= room;
            int nameW = lineFits ? tw : Math.Max(Dpi.S(20), room);
            Draw.Text(g, Fit.Text(title, Fonts.UiSemibold, nameW), Fonts.UiSemibold, new Rectangle(nx, r.Top, nameW, r.Height), nameColor, Draw.Line);
            if (lineFits) Draw.Text(g, en.Line, Fonts.Small, new Rectangle(r.Width - Dpi.S(16) - lw, r.Top, lw, r.Height), T.Text3, Draw.Line | TextFormatFlags.Right);
            if (c.Focus2 && curHead.HasValue && curHead.Value == en.Group) using (Pen p = new Pen(T.Accent, 2f)) g.DrawRectangle(p, 1, r.Top + 1, r.Width - 3, r.Height - 3);
        }

        static string Symbol(MobileGroup g)
        {
            return g == MobileGroup.Attention ? "!" : g == MobileGroup.Waiting ? "\u2026" : g == MobileGroup.Healthy ? "\u2713" : "\u2013";
        }

        void PaintComfortable(Graphics g, Theme T, MobileRow row, Rectangle r)
        {
            int top = r.Top, h = r.Height;
            int ts = Dpi.S(32), x = Dpi.S(16);
            Color tone = Tone(T, row);
            RectangleF tile = new RectangleF(x, top + (h - ts) / 2f, ts, ts);
            Shapes.Fill(g, tile, ts / 2f, Theme.Mix(T.Card, tone, T.IsDark ? 0.24f : 0.14f));
            Draw.Text(g, Symbol(row), Fonts.UiSemibold, Rectangle.Round(tile), tone, Mid);
            int right = r.Width - Dpi.S(16);
            int ageW = Dpi.S(84);
            // The first line holds the name, the facts, the user, the enrolment and the age; the reason has the second line.
            int line1 = top + (h - Fonts.UiSemibold.Height - Fonts.Small.Height - Dpi.S(3)) / 2;
            int l1h = Fonts.UiSemibold.Height;
            Draw.Text(g, row.Age, Fonts.Ui, new Rectangle(right - ageW, line1, ageW, l1h), T.Text2, Draw.Line | TextFormatFlags.Right);
            right -= ageW + Dpi.S(12);
            int nx = x + ts + Dpi.S(12);
            int avail = right - nx;
            bool showUser = avail > Dpi.S(420), showMode = avail > Dpi.S(560);
            int modeW = showMode ? Dpi.S(136) : 0, userW = showUser ? Dpi.S(150) : 0;
            if (showMode) { Draw.Text(g, Fit.Text(row.Mode, Fonts.Small, modeW), Fonts.Small, new Rectangle(right - modeW, line1, modeW, l1h), T.Text3, Draw.Line); right -= modeW + Dpi.S(8); }
            if (showUser) { Draw.Text(g, Fit.Text(row.User, Fonts.Ui, userW), Fonts.Ui, new Rectangle(right - userW, line1, userW, l1h), T.Text2, Draw.Line); right -= userW + Dpi.S(12); }
            int nwid = Math.Max(Dpi.S(40), right - nx);
            int nameW = Draw.Measure(row.Name, Fonts.UiSemibold).Width + 2;
            Draw.Text(g, Fit.Text(row.Name, Fonts.UiSemibold, Math.Min(nameW, nwid)), Fonts.UiSemibold, new Rectangle(nx, line1, Math.Min(nameW, nwid), Fonts.UiSemibold.Height), T.Text, Draw.Line);
            int fx = nx + nameW + Dpi.S(10);
            if (fx + Dpi.S(40) < nx + nwid)
                Draw.Text(g, Fit.Text(row.Facts, Fonts.Small, nx + nwid - fx), Fonts.Small, new Rectangle(fx, line1, nx + nwid - fx, Fonts.UiSemibold.Height), T.Text3, Draw.Line);
            string reason = row.Reason.Length > 0 ? row.Reason : "";
            if (reason.Length > 0)
            {
                Color rc = row.Group == MobileGroup.Attention ? Theme.Readable(T.ErrFg, T.Card) : T.Text2;
                // The reason uses the width of the name and the columns of the user and the mode as well.
                int rw = r.Width - Dpi.S(16) - nx;
                Draw.Text(g, Fit.Text(reason, Fonts.Small, rw), Fonts.Small, new Rectangle(nx, line1 + Fonts.UiSemibold.Height + Dpi.S(3), rw, Fonts.Small.Height + 2), rc, Draw.Line);
            }
        }

        void PaintCompact(Graphics g, Theme T, MobileRow row, Rectangle r)
        {
            int top = r.Top, h = r.Height;
            int x = Dpi.S(16), d = Dpi.S(10);
            Color tone = Tone(T, row);
            using (SolidBrush b = new SolidBrush(tone)) g.FillEllipse(b, x + Dpi.S(4), top + (h - d) / 2, d, d);
            int right = r.Width - Dpi.S(16);
            int nx = x + Dpi.S(30);
            int room = Math.Max(Dpi.S(60), right - nx);
            int nameW = Math.Min(Draw.Measure(row.Name, Fonts.Ui).Width + 2, room * 30 / 100 + Dpi.S(40));
            Draw.Text(g, Fit.Text(row.Name, Fonts.Ui, nameW), Fonts.Ui, new Rectangle(nx, top, nameW, h), T.Text, Draw.Line);
            int cx = nx + nameW + Dpi.S(10);
            int metaW = Math.Max(0, Math.Min((right - cx) * 38 / 100, Dpi.S(300)));
            string meta = row.Facts + " \u00b7 " + row.User;
            if (metaW > Dpi.S(60)) { Draw.Text(g, Fit.Text(meta, Fonts.Small, metaW), Fonts.Small, new Rectangle(cx, top, metaW, h), T.Text3, Draw.Line); cx += metaW + Dpi.S(10); }
            int ageW = Dpi.S(78);
            if (right - cx > ageW + Dpi.S(30)) { Draw.Text(g, row.Age, Fonts.Small, new Rectangle(cx, top, ageW, h), T.Text2, Draw.Line); cx += ageW + Dpi.S(8); }
            int rw = right - cx;
            if (rw > Dpi.S(30) && row.Reason.Length > 0)
                Draw.Text(g, Fit.Text(row.Reason, Fonts.Small, rw), Fonts.Small, new Rectangle(cx, top, rw, h), row.Group == MobileGroup.Attention ? Theme.Readable(T.ErrFg, T.Card) : T.Text2, Draw.Line);
        }

        // ---------- mouse and keys ----------

        int At(Point p)
        {
            for (int k = 0; k < entries.Count; k++) if (p.Y >= tops[k] && p.Y < tops[k] + heights[k]) return k;
            return -1;
        }

        void HoverAt(Point p, Canvas c)
        {
            int k = At(p);
            c.Cursor = k >= 0 ? Cursors.Hand : Cursors.Default;
            if (k != hoverIndex) { hoverIndex = k; c.Invalidate(); }
        }

        void HoverEnd(Canvas c)
        {
            if (hoverIndex != -1) { hoverIndex = -1; c.Invalidate(); }
        }

        void ClickAt(Point p)
        {
            int k = At(p);
            if (k < 0) return;
            canvas.Focus();
            if (entries[k].IsHeader) { curHead = entries[k].Group; Safe.Run(delegate { if (HeaderClicked != null) HeaderClicked(entries[k].Group); }); }
            else Choose(entries[k].Row.Id);
        }

        void Choose(string id)
        {
            curHead = null;
            if (id == selectedId) { canvas.Invalidate(); return; }
            selectedId = id;
            canvas.Invalidate();
            Safe.Run(delegate { if (SelectionChanged != null) SelectionChanged(id); });
        }

        bool InputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Up: case Keys.Down: case Keys.Left: case Keys.Right: case Keys.Home: case Keys.End: case Keys.PageUp: case Keys.PageDown: case Keys.Enter: case Keys.Space: return true;
            }
            return false;
        }

        int Cursor_()
        {
            if (curHead.HasValue) return IndexOfHead(curHead.Value);
            return selectedId == null ? -1 : IndexOfRow(selectedId);
        }

        void GoTo(int k)
        {
            if (k < 0 || k >= entries.Count) return;
            if (entries[k].IsHeader) { curHead = entries[k].Group; canvas.Invalidate(); ScrollTo(k); }
            else { Choose(entries[k].Row.Id); ScrollTo(k); }
        }

        void Key(KeyEventArgs e)
        {
            int cur = Cursor_();
            int n = entries.Count;
            switch (e.KeyCode)
            {
                case Keys.Up: e.Handled = true; GoTo(cur < 0 ? 0 : Math.Max(0, cur - 1)); break;
                case Keys.Down: e.Handled = true; GoTo(cur < 0 ? 0 : Math.Min(n - 1, cur + 1)); break;
                case Keys.PageUp: e.Handled = true; GoTo(cur < 0 ? 0 : Math.Max(0, cur - 8)); break;
                case Keys.PageDown: e.Handled = true; GoTo(cur < 0 ? 0 : Math.Min(n - 1, cur + 8)); break;
                case Keys.Home: e.Handled = true; GoTo(0); break;
                case Keys.End: e.Handled = true; GoTo(n - 1); break;
                case Keys.Left:
                case Keys.Right:
                    {
                        e.Handled = true;
                        if (cur < 0) break;
                        MobileLine en = entries[cur];
                        MobileGroup grp = en.Group;
                        bool open = en.IsHeader ? en.Open : true;
                        bool want = e.KeyCode == Keys.Right;
                        if (en.IsHeader && open != want) { curHead = grp; HeaderClicked(grp); }
                        else if (!en.IsHeader && !want) { curHead = grp; canvas.Invalidate(); GoTo(IndexOfHead(grp)); }
                        break;
                    }
                case Keys.Enter:
                case Keys.Space:
                    e.Handled = true;
                    if (cur >= 0 && entries[cur].IsHeader) HeaderClicked(entries[cur].Group);
                    break;
            }
        }
    }

    // Skeleton rows while the phones are read from Intune.
    sealed class MobileSkeleton : FlatControl
    {
        public MobileSkeleton()
        {
            TabStop = false;
            AccessibleRole = AccessibleRole.Animation;
            AccessibleName = "Reading phones from Intune";
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Bg);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            int rowH = Dpi.S(62);
            Color bar = Theme.Mix(T.Card, T.Text3, T.IsDark ? 0.22f : 0.14f);
            Shapes.Fill(g, new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Dpi.S(12), T.Card);
            Shapes.Stroke(g, new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Dpi.S(12), T.Divider, 1f);
            int[] w1 = { 190, 150, 210, 170, 200, 160, 180 }, w2 = { 330, 260, 300, 280, 340, 250, 310 };
            for (int i = 0; (i + 1) * rowH <= Height - Dpi.S(8) && i < 12; i++)
            {
                int y = Dpi.S(4) + i * rowH;
                Shapes.Fill(g, new RectangleF(Dpi.S(16), y + (rowH - Dpi.S(32)) / 2f, Dpi.S(32), Dpi.S(32)), Dpi.S(16), bar);
                int nx = Dpi.S(60);
                Shapes.Fill(g, new RectangleF(nx, y + Dpi.S(14), Math.Min(Dpi.S(w1[i % 7]), Width - nx - Dpi.S(30)), Dpi.S(12)), Dpi.S(6), bar);
                Shapes.Fill(g, new RectangleF(nx, y + Dpi.S(34), Math.Min(Dpi.S(w2[i % 7]), Width - nx - Dpi.S(30)), Dpi.S(10)), Dpi.S(5), Theme.Mix(T.Card, bar, 0.6f));
            }
        }
    }

    // The page body, for both layouts: the head with the search, the strip of chips, the list with the details of the chosen
    // phone, or the card of the state that takes the place of the list. The window gives it a MobileHost.
    public sealed class MobilePanel : Panel, IThemed
    {
        readonly MobileHost host;
        readonly bool dialog;
        readonly MobileViewModel model;
        Theme theme = Theme.Light();

        readonly Label title = new Label();
        readonly Label customer = new Label();
        readonly Label intro = new Label();
        readonly Label readLine = new Label();
        readonly Label platforms = new Label();
        readonly Label foldLine = new Label();
        readonly Label note = new Label();
        // The quiet line under the chips: what the numbers count.
        readonly Label explain = new Label();
        readonly TextBox search = new TextBox();
        readonly FlatButton bRefresh = new FlatButton("Refresh", null);
        readonly MobileFoldButton foldTop = new MobileFoldButton("Fold the top");
        readonly List<V3Chip> chips = new List<V3Chip>();
        readonly V3Frame frame = new V3Frame();
        readonly Panel tools = new Panel();
        readonly Segmented rowSize = new Segmented("Comfortable", "Compact");
        readonly FlatButton bExpand = new FlatButton("Expand all", null);
        readonly FlatButton bCollapse = new FlatButton("Collapse all", null);
        readonly MobileListView list = new MobileListView();
        readonly MobileDetailPanel details = new MobileDetailPanel();
        readonly MobileSkeleton skeleton = new MobileSkeleton();
        readonly System.Windows.Forms.Timer typing = new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer retry = new System.Windows.Forms.Timer();
        Control card;
        string cardSig = "";
        MobileLoader loader;
        readonly HashSet<string> reading = new HashSet<string>();
        string lastCustomer;
        bool active, busy, building, shot, detailsFolded, ignoreFolds;
        // Which answers of the reads away from the window still count (see MobileTickets).
        readonly MobileTickets tickets = new MobileTickets();

        static MobilePrefs Prefs
        {
            get { return MobilePrefs.Current ?? (MobilePrefs.Current = new MobilePrefs(new MemorySettingStore(), delegate { return WatchPrefs.Current != null && WatchPrefs.Current.Compact; })); }
        }

        public MobilePanel(MobileHost host, bool dialog)
        {
            this.host = host ?? new MobileHost();
            this.dialog = dialog;
            model = new MobileViewModel(MobileSeam.Verdicts());
            DoubleBuffered = true;
            AccessibleName = MobilePageText.PageTitle;
            title.Text = MobilePageText.PageTitle;
            title.Font = Fonts.Display;
            title.AutoSize = false;
            customer.Font = Fonts.Heading;
            intro.Font = Fonts.Ui;
            intro.Text = MobilePageText.Intro;
            readLine.Font = Fonts.Small;
            platforms.Font = Fonts.Small;
            foldLine.Font = Fonts.Small;
            note.Font = Fonts.Ui;
            explain.Font = Fonts.Small;
            foreach (Label l in new Label[] { title, customer, intro, readLine, platforms, foldLine, note, explain }) { l.AutoSize = false; l.AutoEllipsis = true; Controls.Add(l); }
            search.BorderStyle = BorderStyle.FixedSingle;
            search.Font = Fonts.Ui;
            // The hint text needs the window handle, and is lost when the handle is made again.
            search.HandleCreated += delegate { Draw.Cue(search, MobilePageText.SearchCue); };
            search.AccessibleName = "Search phones";
            Controls.Add(search);
            bRefresh.Outline = true;
            Controls.Add(bRefresh);
            foldTop.Click += Safe.Wrap(delegate { Prefs.TopFolded = !Prefs.TopFolded; LayoutAll(); });
            Controls.Add(foldTop);
            AddChip(MobileGroup.Attention, 1);
            AddChip(MobileGroup.Waiting, 2);
            AddChip(MobileGroup.Quiet, 0);
            AddChip(MobileGroup.Healthy, 0);
            tools.Height = Dpi.S(44);
            tools.Dock = DockStyle.Top;
            foreach (Control c in new Control[] { rowSize, bExpand, bCollapse })
            {
                FlatButton fb = c as FlatButton;
                if (fb != null) { fb.Compact = true; fb.AutoWidth(); }
                tools.Controls.Add(c);
            }
            tools.Resize += delegate { LayTools(); };
            list.Dock = DockStyle.Fill;
            frame.Padding = new Padding(1);
            frame.Controls.Add(list);
            frame.Controls.Add(tools);
            Controls.Add(frame);
            Controls.Add(details);
            Controls.Add(skeleton);
            skeleton.Visible = false;

            typing.Interval = 250;
            typing.Tick += Safe.Wrap(delegate { typing.Stop(); model.Search = search.Text; Render(); });
            search.TextChanged += delegate { typing.Stop(); typing.Start(); };
            bRefresh.Click += Safe.Wrap(delegate { Refresh(true); });
            rowSize.Changed += Safe.Wrap(delegate { if (building) return; Prefs.Compact = rowSize.Selected == 1; Render(); });
            bExpand.Click += Safe.Wrap(delegate { model.ExpandAll(); SaveFolds(); Render(); });
            bCollapse.Click += Safe.Wrap(delegate { model.CollapseAll(); SaveFolds(); Render(); });
            list.HeaderClicked += delegate (MobileGroup g) { Safe.Run(delegate { model.Toggle(g); SaveFolds(); Render(); }); };
            list.SelectionChanged += delegate (string id) { Safe.Run(delegate { Picked(id); }); };
            details.FoldToggled += delegate { Safe.Run(delegate { detailsFolded = !detailsFolded; details.Folded = detailsFolded; LayoutAll(); }); };
            details.bCopy.Click += Safe.Wrap(delegate { CopyOne(); });
            details.bDiag.Click += Safe.Wrap(delegate { CopyDiag(); });
            details.bRefresh.Click += Safe.Wrap(delegate { ReadOneAgain(); });
            details.bIntune.Click += Safe.Wrap(delegate { if (this.host.OpenIntune != null) this.host.OpenIntune(model.Selected); });
            details.bSignIn.Click += Safe.Wrap(delegate { if (this.host.SignIn != null) this.host.SignIn(); });
            tick.Interval = 30000;
            tick.Tick += Safe.Wrap(delegate { if (active && !shot && model.List != null && this.host.SignedIn != null && !this.host.SignedIn()) { Forget(); return; } if (active && !busy && !shot && !retry.Enabled && !model.ListIsFresh(DateTime.UtcNow)) Refresh(false); });
            retry.Tick += Safe.Wrap(delegate { retry.Stop(); if (active) Refresh(true); });
            Resize += delegate { LayoutAll(); };
        }

        void AddChip(MobileGroup g, int tone)
        {
            V3Chip c = new V3Chip(MobilePageText.GroupKey(g), MobilePageText.GroupName(g), tone);
            c.Click += Safe.Wrap(delegate { model.ClickChip(c.ChipId); Render(); });
            chips.Add(c);
            Controls.Add(c);
        }

        public MobileViewModel Model { get { return model; } }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Cancel();
                typing.Dispose();
                tick.Dispose();
                retry.Dispose();
            }
            base.Dispose(disposing);
        }

        // ---------- life ----------

        // The page is shown: read now if nothing is there or it is old, and keep it fresh.
        public void Start()
        {
            active = true;
            tick.Start();
            Refresh(false);
        }

        // The page is left: nothing keeps reading. What was read stays in memory until sign-out or a customer switch.
        public void Stop()
        {
            active = false;
            tick.Stop();
            retry.Stop();
            Cancel();
        }

        void Cancel()
        {
            tickets.Cancel();
            if (loader != null) loader.Cancel();
            loader = null;
            busy = false;
            reading.Clear();
        }

        // The customer was switched or signed out: everything of the old one goes.
        public void Forget()
        {
            Cancel();
            model.Clear();
            if (!host.Demo) MobileSeam.Forget();
            Render();
            // After the window has finished the sign-out or the switch that called this, the page reads for what is there now.
            if (active && !shot && IsHandleCreated)
            {
                try { BeginInvoke((MethodInvoker)delegate { Safe.Run(delegate { if (active) Refresh(true); }); }); }
                catch (InvalidOperationException) { }
            }
        }

        public void CustomerChanged()
        {
            string c = host.Customer != null ? host.Customer() : "";
            if (c != lastCustomer) Forget();
        }

        public bool FocusSearch()
        {
            if (!search.Visible) return false;
            search.Focus();
            search.SelectAll();
            return true;
        }

        // Reads the list again (force) or only when the list is older than five minutes.
        public void Refresh(bool force)
        {
            string cust = host.Customer != null ? host.Customer() : "";
            if (lastCustomer != null && cust != lastCustomer) { Cancel(); model.Clear(); }
            lastCustomer = cust;
            model.Customer = cust;
            bool signed = host.SignedIn == null || host.SignedIn();
            model.SignedIn = signed;
            model.ConsentMissing = signed && !host.Demo && host.ConsentMissing != null && host.ConsentMissing();
            if (!signed || model.ConsentMissing)
            {
                Cancel();
                model.Clear();
                Render();
                return;
            }
            if (busy) return;
            if (!force && model.ListIsFresh(DateTime.UtcNow)) { Render(); return; }
            IMobileSource src = host.Source != null ? host.Source() : null;
            if (src == null)
            {
                model.ErrorText = host.NoSourceText != null ? host.NoSourceText() : "The phones cannot be read in this build.";
                model.Loading = false;
                Render();
                return;
            }
            model.ErrorText = "";
            model.Loading = model.List == null;
            busy = true;
            int gen = tickets.NewList();
            MobileLoader l = new MobileLoader(src, model.Verdicts);
            l.ThrottledUntilUtc = host.ThrottledUntilUtc;
            l.Refresh = force;
            loader = l;
            Func<bool> current = delegate { return tickets.ListCurrent(gen); };
            l.ListRead = delegate (MobileList got) { Post(current, delegate { OnList(got); }); };
            l.DetailRead = delegate (string id, MobileDetail d) { Post(current, delegate { model.SetDetail(id, d); reading.Remove(id); Render(); }); };
            l.Failed = delegate (string text) { Post(current, delegate { OnFailed(text); }); };
            l.Done = delegate { Post(current, delegate { busy = false; Render(); }); };
            Render();
            if (host.Demo) { l.Run(); return; }
            Thread th = new Thread(delegate () { try { l.Run(); } catch (Exception) { } });
            th.IsBackground = true;
            th.Name = "TrackVice phones";
            th.Priority = ThreadPriority.BelowNormal;
            th.Start();
        }

        // Runs on the window thread. A call from an older read (the customer changed, the page was left) is dropped.
        void Post(Func<bool> current, Action a)
        {
            if (host.Demo) { if (current()) a(); return; }
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke((MethodInvoker)delegate { if (current()) Safe.Run(delegate { a(); }); });
            }
            catch (InvalidOperationException) { }
        }

        void OnList(MobileList got)
        {
            model.SetList(got, DateTime.UtcNow);
            if (!ignoreFolds && !foldsLoaded) { model.LoadFolds(Prefs.Groups); foldsLoaded = true; }
            retry.Stop();
            if (got.Throttled && got.WaitUntilUtc > DateTime.UtcNow)
            {
                double ms = Math.Max(1000, Math.Min((got.WaitUntilUtc - DateTime.UtcNow).TotalMilliseconds + 1000, 15 * 60 * 1000));
                retry.Interval = (int)ms;
                retry.Start();
            }
            Render();
        }

        bool foldsLoaded;

        void OnFailed(string text)
        {
            busy = false;
            if (model.List == null) { model.Loading = false; model.ErrorText = text ?? "Intune did not answer."; }
            else if (host.Status != null) host.Status("The phones could not be read again: " + text);
            Render();
        }

        void SaveFolds()
        {
            if (!ignoreFolds) Prefs.SetGroups(model.Folds());
        }

        // ---------- the open phone ----------

        void Picked(string id)
        {
            model.Selected = id;
            ReadOneIfNeeded(false);
            Render();
        }

        void ReadOneIfNeeded(bool force)
        {
            string id = model.Selected;
            if (id == null || reading.Contains(id)) return;
            DateTime now = DateTime.UtcNow;
            if (!force && model.DetailIsFresh(id, now)) return;
            if (force && !model.MayReadAgain(id, now)) return;
            MobileRow row = model.RowOf(id);
            if (row == null || host.Source == null) return;
            IMobileSource src = host.Source();
            if (src == null) return;
            reading.Add(id);
            // A read of the list that starts meanwhile (Refresh, the 5-minute tick) does not drop this answer: only leaving the
            // page, a customer switch or a sign-out does, and those empty reading too.
            int ticket = tickets.Detail();
            Func<bool> current = delegate { return tickets.DetailCurrent(ticket); };
            MobileDevice dev = row.Device;
            MobileLoader l = new MobileLoader(src, model.Verdicts);
            l.Refresh = force;
            l.DetailWaiting = delegate (string waitId, DateTime until) { Post(current, delegate { model.SetWaiting(waitId, until); Render(); }); };
            if (host.Demo)
            {
                MobileDetail d = l.ReadOne(dev);
                reading.Remove(id);
                model.ClearWaiting(id);
                if (d != null) model.SetDetail(id, d);
                return;
            }
            Thread th = new Thread(delegate ()
            {
                MobileDetail d = l.ReadOne(dev);
                Post(current, delegate { reading.Remove(id); model.ClearWaiting(id); if (d != null) model.SetDetail(id, d); Render(); });
            });
            th.IsBackground = true;
            th.Name = "TrackVice phone";
            th.Start();
        }

        void ReadOneAgain()
        {
            string id = model.Selected;
            if (id == null) return;
            if (!model.MayReadAgain(id, DateTime.UtcNow)) { if (host.Status != null) host.Status("This phone was read a moment ago."); return; }
            ReadOneIfNeeded(true);
            Render();
        }

        void CopyDiag()
        {
            string t = model.CopyDiagnostics(model.Selected);
            if (t.Length > 0 && host.Copy != null) { host.Copy(t); if (host.Status != null) host.Status("Diagnostics copied. They hold no phone, user or id."); }
        }

        void CopyOne()
        {
            string t = model.CopyDetails(model.Selected);
            if (t.Length > 0 && host.Copy != null) host.Copy(t);
        }

        // ---------- the page ----------

        // Shows what the model holds: the list, or the card of the state.
        public void Render()
        {
            if (building) return;
            building = true;
            try
            {
                list.Compact = Prefs.Compact;
                rowSize.Selected = Prefs.Compact ? 1 : 0;
                details.Folded = detailsFolded;
                MobileStateCard c = model.Card();
                bool ready = c == null;
                foreach (V3Chip chip in chips)
                {
                    foreach (MobileChip mc in model.Chips()) if (mc.Id == chip.ChipId) { chip.Count = mc.Count; chip.Checked = mc.On; }
                }
                customer.Text = string.IsNullOrEmpty(model.Customer) ? "" : model.Customer;
                platforms.Text = model.PlatformLine();
                readLine.Text = busy && model.List != null ? "Reading\u2026" : model.ReadLine();
                string n = model.ThrottleLine();
                if (n.Length == 0) n = model.PartialLine();
                note.Text = n;
                explain.Text = model.ExplainLine();
                foldLine.Text = FoldText();
                string nd = model.NoDetailLine();
                intro.Text = MobilePageText.Intro + (nd.Length > 0 ? " " + nd + "." : "");
                if (ready)
                {
                    MobileRow sel = model.SelectedRow();
                    list.SetEntries(model.Entries(), sel != null ? sel.Id : null);
                    if (sel != null) { ReadOneIfNeeded(false); details.Set(model.Detail(sel.Id)); }
                    else details.SetEmpty("No phone is chosen.");
                    list.EmptyText = model.Total > 0 ? "No phones match." : "No phones.";
                }
                SetCard(c);
                LayoutAll();
            }
            finally { building = false; }
        }

        string FoldText()
        {
            List<string> parts = new List<string>();
            foreach (MobileChip c in model.Chips()) parts.Add(c.Label + " " + c.Count.ToString("N0", CultureInfo.InvariantCulture));
            return string.Join(" \u00b7 ", parts.ToArray());
        }

        void SetCard(MobileStateCard c)
        {
            string sig = c == null ? "" : c.Kind + "|" + c.Title + "|" + c.Text;
            if (sig == cardSig && (card != null || c == null)) return;
            cardSig = sig;
            if (card != null) { Controls.Remove(card); card.Dispose(); card = null; }
            skeleton.Visible = c != null && c.Skeleton;
            if (c == null) return;
            List<Control> buttons = new List<Control>();
            foreach (string id in c.Buttons)
            {
                string bid = id;
                FlatButton b = new FlatButton(MobileButtons.Label(bid), null);
                b.Primary = buttons.Count == 0 && bid != MobileButtons.Cancel && bid != MobileButtons.CopyDetails;
                b.Click += Safe.Wrap(delegate { Button(bid); });
                buttons.Add(b);
            }
            StatusCard.Kinds kind = c.Tone == MobileCardKind.Problem ? StatusCard.Kinds.Problem : c.Tone == MobileCardKind.Waiting ? StatusCard.Kinds.Waiting : StatusCard.Kinds.Note;
            StatusCard sc = new StatusCard(kind, c.Title, c.Text, buttons.ToArray());
            sc.ApplyTheme(theme);
            card = sc;
            Controls.Add(card);
        }

        void Button(string id)
        {
            switch (id)
            {
                case MobileButtons.SignIn:
                case MobileButtons.SignInAgain:
                    if (host.SignIn != null) host.SignIn();
                    break;
                case MobileButtons.CopyAdmin:
                    if (host.AdminMessage != null && host.Copy != null) { host.Copy(host.AdminMessage()); if (host.Status != null) host.Status(AdminConsent.Copied); }
                    break;
                case MobileButtons.CopyRequest:
                    if (host.RoleRequest != null && host.Copy != null) host.Copy(host.RoleRequest());
                    break;
                case MobileButtons.Cancel:
                    Cancel();
                    if (model.List == null) { model.Loading = false; model.ErrorText = "Reading was cancelled."; }
                    Render();
                    break;
                case MobileButtons.OpenIntune:
                    if (host.OpenIntune != null) host.OpenIntune(null);
                    break;
                case MobileButtons.ReadAgain:
                    Refresh(true);
                    break;
                case MobileButtons.CopyDetails:
                    if (host.Copy != null) host.Copy(model.ErrorDetails());
                    break;
            }
        }

        // ---------- layout ----------

        void LayTools()
        {
            int pad = Dpi.S(10), gap = Dpi.S(8);
            int right = tools.Width - pad;
            // The row size stays longest; then the small buttons.
            Control[] order = new Control[] { rowSize, bExpand, bCollapse };
            int total = rowSize.Width + gap + bExpand.Width + gap + bCollapse.Width;
            bool all = total <= tools.Width - pad * 2;
            rowSize.Visible = true;
            bExpand.Visible = bCollapse.Visible = all || rowSize.Width + gap + bExpand.Width <= tools.Width - pad * 2;
            bCollapse.Visible = all;
            bExpand.Visible = all || bExpand.Visible;
            int x = right;
            foreach (Control c in new Control[] { bCollapse, bExpand, rowSize })
            {
                if (!c.Visible) continue;
                x -= c.Width;
                c.Location = new Point(x, (tools.Height - c.Height) / 2);
                x -= gap;
            }
            if (order.Length == 0) return;
        }

        void LayoutAll()
        {
            if (Width < 50 || Height < 50) return;
            SuspendLayout();
            int pad = Dpi.S(dialog ? 16 : 24);
            int w = Width - pad * 2;
            int y = Dpi.S(dialog ? 12 : 16);
            bool top = Prefs.TopFolded;
            MobilePageKind kind = model.Kind;
            bool ready = kind == MobilePageKind.Ready;
            bool signedUp = kind != MobilePageKind.NotSignedIn && kind != MobilePageKind.ConsentMissing;
            int rowH = Dpi.S(40);
            // Row 1: the title and the customer at the left; fold, refresh, the read time and the search at the right.
            foldTop.Direction = top ? 3 : 2;
            foldTop.AccessibleName = top ? "Show the top" : "Fold the top";
            foldTop.Visible = ready;
            int right = pad + w;
            if (foldTop.Visible) { right -= foldTop.Width; foldTop.Location = new Point(right, y + (rowH - foldTop.Height) / 2); right -= Dpi.S(8); }
            bRefresh.Visible = signedUp;
            if (bRefresh.Visible) { right -= bRefresh.Width; bRefresh.Location = new Point(right, y + (rowH - bRefresh.Height) / 2); right -= Dpi.S(12); }
            string rl = readLine.Text;
            int rw = Draw.Measure(rl, Fonts.Small).Width + 4;
            readLine.Visible = signedUp && rl.Length > 0 && w > Dpi.S(620);
            if (readLine.Visible) { right -= rw; readLine.SetBounds(right, y, rw, rowH); readLine.TextAlign = ContentAlignment.MiddleRight; right -= Dpi.S(12); }
            search.Visible = ready;
            int sw = Math.Min(Dpi.S(260), Math.Max(Dpi.S(120), w / 4));
            if (search.Visible) { right -= sw; search.SetBounds(right, y + (rowH - search.Height) / 2, sw, search.Height); right -= Dpi.S(12); }
            int tw = Draw.Measure(title.Text, Fonts.Display).Width + Dpi.S(8);
            title.SetBounds(pad, y, tw, rowH);
            title.TextAlign = ContentAlignment.MiddleLeft;
            customer.Visible = customer.Text.Length > 0;
            int cx = pad + tw + Dpi.S(8);
            int cw = Draw.Measure(customer.Text, Fonts.Heading).Width + 4;
            customer.SetBounds(cx, y, Math.Min(cw, Math.Max(Dpi.S(40), right - cx)), rowH);
            customer.TextAlign = ContentAlignment.MiddleLeft;
            bool foldLineOn = top && ready;
            foldLine.Visible = foldLineOn;
            if (foldLineOn)
            {
                int fx = customer.Visible ? customer.Right + Dpi.S(16) : cx;
                foldLine.SetBounds(fx, y, Math.Max(0, right - fx), rowH);
                foldLine.TextAlign = ContentAlignment.MiddleLeft;
            }
            y += rowH;
            // Row 2: what the page shows.
            intro.Visible = ready && !top;
            if (intro.Visible) { intro.SetBounds(pad, y, w, Dpi.S(22)); y += Dpi.S(26); }
            // Row 3: the chips and the platforms.
            bool strip = ready && !top;
            foreach (V3Chip c in chips) c.Visible = strip;
            platforms.Visible = strip;
            if (strip)
            {
                int x = pad;
                foreach (V3Chip c in chips) { c.Location = new Point(x, y); x += c.Width + Dpi.S(8); }
                int pw = Draw.Measure(platforms.Text, Fonts.Small).Width + 4;
                if (x + pw + Dpi.S(8) <= pad + w) { platforms.SetBounds(pad + w - pw, y, pw, chips[0].Height); platforms.TextAlign = ContentAlignment.MiddleRight; }
                else platforms.Visible = false;
                y += chips[0].Height + Dpi.S(6);
            }
            explain.Visible = strip && explain.Text.Length > 0;
            if (explain.Visible)
            {
                int eh = Math.Max(Dpi.S(20), Draw.WrapHeight(explain.Text, Fonts.Small, w) + 2);
                explain.AutoEllipsis = false;
                explain.SetBounds(pad, y, w, eh);
                y += eh + Dpi.S(6);
            }
            else if (strip) y += Dpi.S(4);
            note.Visible = ready && note.Text.Length > 0;
            if (note.Visible) { note.SetBounds(pad, y, w, Dpi.S(22)); y += Dpi.S(28); }
            else if (!strip) y += Dpi.S(4);
            else y += 0;
            int bottom = Height - Dpi.S(dialog ? 12 : 16);
            int bh = Math.Max(Dpi.S(160), bottom - y);
            bool body = ready;
            frame.Visible = body;
            details.Visible = body;
            if (card != null)
            {
                int ch = card is IMeasured ? ((IMeasured)card).Measure(Math.Min(w, Dpi.S(820))) : Dpi.S(120);
                card.SetBounds(pad, y + Dpi.S(8), Math.Min(w, Dpi.S(820)), ch);
                if (skeleton.Visible)
                {
                    int sy = card.Bottom + Dpi.S(16);
                    skeleton.SetBounds(pad, sy, w, Math.Max(Dpi.S(120), bottom - sy));
                }
            }
            if (body)
            {
                bool two = w >= Dpi.S(900);
                int gap = Dpi.S(16);
                if (two)
                {
                    int dw = detailsFolded ? MobileDetailPanel.FoldedWidth : Math.Max(Dpi.S(340), (w - gap) * 40 / 100);
                    int lw = w - dw - gap;
                    frame.SetBounds(pad, y, lw, bh);
                    details.SetBounds(pad + lw + gap, y, dw, bh);
                }
                else
                {
                    int lh = detailsFolded ? bh - Dpi.S(56) - gap : bh * 52 / 100;
                    frame.SetBounds(pad, y, w, lh);
                    details.SetBounds(pad, y + lh + gap, w, bh - lh - gap);
                }
                details.BackColor = theme.Card;
            }
            ResumeLayout(true);
            Invalidate(true);
        }

        public void ApplyTheme(Theme t)
        {
            theme = t;
            BackColor = t.Bg;
            ForeColor = t.Text;
            foreach (Label l in new Label[] { title, customer, intro, readLine, platforms, foldLine, note, explain })
            {
                l.BackColor = t.Bg;
                l.ForeColor = t.Text2;
            }
            title.ForeColor = t.Text;
            customer.ForeColor = t.Text2;
            readLine.ForeColor = t.Text3;
            platforms.ForeColor = t.Text3;
            explain.ForeColor = t.Text3;
            note.ForeColor = t.WarnFg;
            search.BackColor = t.Field;
            search.ForeColor = t.Text;
            bRefresh.ApplyTheme(t);
            foldTop.ApplyTheme(t);
            foreach (V3Chip c in chips) c.ApplyTheme(t);
            frame.Th = t;
            frame.BackColor = t.Card;
            tools.BackColor = t.Card;
            rowSize.ApplyTheme(t);
            bExpand.ApplyTheme(t);
            bCollapse.ApplyTheme(t);
            bExpand.Outline = bCollapse.Outline = true;
            list.ApplyTheme(t);
            details.ApplyTheme(t);
            skeleton.ApplyTheme(t);
            IThemed ct = card as IThemed;
            if (ct != null) ct.ApplyTheme(t);
            Invalidate(true);
        }

        // ---------- pictures ----------

        // --select signin|consent|norole|empty|error|loading|throttled: the page in one of its states, for pictures. True when the
        // word was one of these (it is then not a phone to pick).
        bool ForceState(string word)
        {
            DateTime now = DateTime.UtcNow;
            switch (word)
            {
                case "signin": model.Clear(); model.SignedIn = false; break;
                case "consent": model.Clear(); model.ConsentMissing = true; break;
                case "norole": { MobileList l = new MobileList(); l.NoRole = true; model.SetList(l, now); break; }
                case "empty": model.SetList(new MobileList(), now); break;
                case "error": model.Clear(); model.ErrorText = "Microsoft Graph answered with an error (HTTP 500). Intune did not give the list of devices."; break;
                case "loading": model.Clear(); model.Loading = true; busy = true; break;
                case "throttled": if (model.List != null) { model.List.Throttled = true; model.List.WaitUntilUtc = now.AddMinutes(5); model.SetList(model.List, now); } break;
                default: return false;
            }
            return true;
        }

        // --pick (a name, user or serial), --rows compact|comfortable, --groups open|fold|auto, --top fold. Reads at once
        // and does not touch what is saved. The picture is taken after this.
        public void Shot(string pick, string rows, string groups, bool topFolded, bool detailsFold)
        {
            shot = true;
            active = true;
            Prefs.ReadOnly = true;
            if (rows == "compact" || rows == "comfortable") Prefs.Compact = rows == "compact";
            if (topFolded) Prefs.TopFolded = true;
            detailsFolded = detailsFold;
            ignoreFolds = true;
            model.LoadFolds(null);
            Refresh(true);
            if (groups == "open") model.ExpandAll();
            else if (groups == "fold" || groups == "folded") model.CollapseAll();
            if (ForceState(pick)) pick = null;
            if (!string.IsNullOrEmpty(pick))
            {
                MobileRow r = model.Find(pick);
                if (r != null)
                {
                    model.Selected = r.Id;
                    // Its group opens, so the row shows in the list.
                    if (!model.IsOpen(r.Group) && groups != "fold" && groups != "folded") model.SetOpen(r.Group, true);
                    ReadOneIfNeeded(false);
                }
            }
            Render();
            if (model.Selected != null) list.Select(model.Selected, true);
        }
    }

    // The Mobile page of the new layout: the page the shell shows for the sidebar item Mobile (Ctrl+7). It follows the customer
    // filter and ignores the time range (the button is greyed): a phone has a state, not a period.
    public sealed class V3MobilePage : ShellPage
    {
        readonly MobilePanel panel;

        public V3MobilePage(MobileHost host)
        {
            AccessibleName = MobilePageText.PageTitle;
            panel = new MobilePanel(host, false);
            panel.Dock = DockStyle.Fill;
            Controls.Add(panel);
        }

        public MobilePanel Panel { get { return panel; } }

        public override string Id { get { return ShellPages.Mobile; } }
        public override string Title { get { return MobilePageText.PageTitle; } }
        public override bool UsesTimeRange { get { return false; } }
        public override bool UsesCustomerFilter { get { return true; } }

        public override void Activate(ShellContext ctx, string state)
        {
            base.Activate(ctx, state);
            panel.ApplyTheme(Theme ?? (ctx != null && ctx.Theme != null ? ctx.Theme() : Theme.Light()));
            panel.Start();
        }

        public override void Deactivate() { panel.Stop(); }

        public override void CustomerChanged(string customer) { panel.CustomerChanged(); }

        public override void RefreshNow(bool force) { panel.Refresh(true); }

        public override bool FocusSearch() { return panel.FocusSearch(); }

        public override void ApplyTheme(Theme t)
        {
            base.ApplyTheme(t);
            panel.ApplyTheme(t);
        }

        // The shot flags: --pick <phone> (r.Select), --rows, --groups fold|open, --top fold, --details fold.
        public override void Shot(ShotRequest r)
        {
            panel.Shot(r != null ? r.Select : null, r != null ? r.Rows : null, r != null ? r.Groups : null, r != null && r.TopFolded, r != null && r.DetailsFolded);
        }
    }
}
