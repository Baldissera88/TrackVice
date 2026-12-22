namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Windows.Forms;

    // The sidebar of the new layout: the pages, then Vice tools, and at the bottom Settings, Help and Fold.
    public sealed class ShellSidebar : FlatControl
    {
        public const string Tools = "tools", Help = "help", Fold = "fold";

        sealed class Item
        {
            public string Id, Label, Glyph;
            public bool Bottom;
        }

        static Item I(string id, string label, string glyph, bool bottom)
        {
            Item i = new Item();
            i.Id = id;
            i.Label = label;
            i.Glyph = glyph;
            i.Bottom = bottom;
            return i;
        }

        static readonly Item[] items = Build();

        // The Mobile item sits after Devices, and only while Features.Mobile is on.
        static Item[] Build()
        {
            List<Item> l = new List<Item>();
            l.Add(I(ShellPages.Overview, "Overview", Glyphs2.Apps, false));
            l.Add(I(ShellPages.Watch, "Watch", Glyphs.Watch, false));
            l.Add(I(ShellPages.Devices, "Devices", Glyphs2.Device, false));
            if (Features.Mobile) l.Add(I(ShellPages.Mobile, "Mobile", MobilePageText.Glyph, false));
            l.Add(I(ShellPages.Customers, "Customers", Glyphs2.People, false));
            l.Add(I(ShellPages.Reports, "Reports", Glyphs.Log, false));
            l.Add(I(Tools, "Vice tools", Glyphs2.Tools, false));
            l.Add(I(ShellPages.Settings, "Settings", Glyphs2.Settings, true));
            l.Add(I(Help, "Help", Glyphs2.Help, true));
            l.Add(I(Fold, "Fold to icons", Glyphs2.Back, true));
            return l.ToArray();
        }

        public static int OpenWidth { get { return Dpi.S(208); } }
        public static int FoldedWidth { get { return Dpi.S(56); } }

        readonly ToolTip tip = new ToolTip();
        readonly BrandMark brand = new BrandMark();
        string selected = ShellPages.Overview, watchSub = "";
        int hot = -1, cursor;
        bool folded;
        public event Action<string> Picked;

        public ShellSidebar()
        {
            TabStop = true;
            Cursor = Cursors.Hand;
            AccessibleName = "Main";
            Dock = DockStyle.Left;
            Width = OpenWidth;
            Controls.Add(brand);
            brand.Cursor = Cursors.Default;
            LayoutBrand();
        }

        public bool Folded
        {
            get { return folded; }
            set
            {
                if (folded == value && Width == (value ? FoldedWidth : OpenWidth)) return;
                folded = value;
                Width = folded ? FoldedWidth : OpenWidth;
                LayoutBrand();
                Invalidate();
            }
        }

        public string Selected
        {
            get { return selected; }
            set { if (selected == value) return; selected = value; Invalidate(); }
        }

        // The device name under Watch, when a device other than this PC is open.
        public string WatchSub
        {
            get { return watchSub; }
            set { value = value ?? ""; if (watchSub == value) return; watchSub = value; Invalidate(); }
        }

        void LayoutBrand()
        {
            brand.Location = new Point(folded ? (FoldedWidth - brand.Width) / 2 : Dpi.S(20), Dpi.S(14));
        }

        // Lower rows in a short window, so the items at the bottom never lie over the ones at the top.
        int RowH { get { return Math.Max(Dpi.S(20), Math.Min(Dpi.S(44), (Height - FirstTop - Dpi.S(10)) / items.Length)); } }

        int FirstTop { get { return Dpi.S(14) + brand.Height + Dpi.S(18); } }

        Rectangle RowRect(int i)
        {
            int top = 0, n = 0;
            for (int k = 0; k < items.Length; k++) if (items[k].Bottom) n++;
            if (!items[i].Bottom) top = FirstTop + i * RowH;
            else
            {
                int j = i - (items.Length - n);
                top = Height - Dpi.S(10) - (n - j) * RowH;
            }
            return new Rectangle(Dpi.S(8), top, Math.Max(0, Width - Dpi.S(16)), RowH - Dpi.S(4));
        }

        public Rectangle BoundsOf(string id)
        {
            for (int i = 0; i < items.Length; i++) if (items[i].Id == id) return RowRect(i);
            return Rectangle.Empty;
        }

        int IndexAt(Point p)
        {
            for (int i = 0; i < items.Length; i++) if (RowRect(i).Contains(p)) return i;
            return -1;
        }

        int SelectedIndex
        {
            get
            {
                for (int i = 0; i < items.Length; i++) if (items[i].Id == selected) return i;
                return -1;
            }
        }

        string LabelOf(int i)
        {
            return items[i].Id == Fold && folded ? "Unfold" : items[i].Label;
        }

        void Pick(int i)
        {
            if (i < 0 || i >= items.Length) return;
            cursor = i;
            if (Picked != null) Picked(items[i].Id);
        }

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            PaintedAccessible a = new PaintedAccessible(this, AccessibleRole.List);
            a.Count = delegate { return items.Length; };
            a.ItemName = delegate (int i) { return LabelOf(i) + (items[i].Id == ShellPages.Watch && watchSub.Length > 0 ? ", " + watchSub : ""); };
            a.ItemBounds = RowRect;
            a.ItemSelected = delegate (int i) { return items[i].Id == selected; };
            a.Pick = Pick;
            a.FocusedItem = delegate { return cursor; };
            a.ValueText = delegate { int i = SelectedIndex; return i >= 0 ? items[i].Label : ""; };
            return a;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(T.Bg);
            using (Pen p = new Pen(T.Divider)) g.DrawLine(p, Width - 1, 0, Width - 1, Height);
            bool icons = Fonts.Icons != null;
            if (!folded) Draw.Text(g, "TrackVice", Fonts.Heading, new Rectangle(brand.Right + Dpi.S(10), brand.Top, Width - brand.Right - Dpi.S(16), brand.Height), T.Text, Draw.Line);
            for (int i = 0; i < items.Length; i++)
            {
                Rectangle r = RowRect(i);
                bool sel = items[i].Id == selected;
                if (sel)
                {
                    Shapes.Fill(g, r, Dpi.S(8), Theme.Mix(T.Bg, T.Accent, T.IsDark ? 0.22f : 0.13f));
                    Shapes.Fill(g, new RectangleF(r.X, r.Y + r.Height / 4, Dpi.S(3), r.Height - r.Height / 4 * 2), 1.5f, T.Accent);
                }
                else if (i == hot) Shapes.Fill(g, r, Dpi.S(8), T.Hover);
                Color fg = sel ? T.Text : T.Text2;
                Font f = sel ? Fonts.UiSemibold : Fonts.Ui;
                string label = LabelOf(i);
                bool fold = items[i].Id == Fold;
                if (folded)
                {
                    if (fold) Draw.Text(g, "»", f, r, fg, Draw.Line | TextFormatFlags.HorizontalCenter);
                    else if (icons) Draw.Glyph(g, items[i].Glyph, r, sel ? T.Accent : fg);
                    else Draw.Text(g, label.Substring(0, 1), f, r, sel ? T.Accent : fg, Draw.Line | TextFormatFlags.HorizontalCenter);
                }
                else if (fold)
                {
                    Draw.Text(g, "« " + label, f, new Rectangle(r.X + Dpi.S(14), r.Y, r.Width - Dpi.S(20), r.Height), T.Text3, Draw.Line);
                }
                else
                {
                    int x = r.X + Dpi.S(14);
                    if (icons)
                    {
                        Draw.Glyph(g, items[i].Glyph, new Rectangle(x - Dpi.S(2), r.Y, Dpi.S(20), r.Height), sel ? T.Accent : fg);
                        x += Dpi.S(30);
                    }
                    bool sub = items[i].Id == ShellPages.Watch && watchSub.Length > 0 && r.Height >= Dpi.S(34);
                    if (sub)
                    {
                        int h = r.Height / 2 + Dpi.S(2);
                        Draw.Text(g, label, f, new Rectangle(x, r.Y + Dpi.S(1), r.Right - x - Dpi.S(8), h), fg, Draw.Line);
                        Draw.Text(g, watchSub, Fonts.Small, new Rectangle(x, r.Y + h - Dpi.S(2), r.Right - x - Dpi.S(8), r.Height - h), T.Text3, Draw.Line);
                    }
                    else Draw.Text(g, label, f, new Rectangle(x, r.Y, r.Right - x - Dpi.S(8), r.Height), fg, Draw.Line);
                }
            }
            if (Focused && ShowFocusCues && cursor >= 0 && cursor < items.Length) Shapes.Stroke(g, RowRect(cursor), Dpi.S(8), T.Text, 2f);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = IndexAt(e.Location);
            if (i != hot)
            {
                hot = i;
                Invalidate();
                tip.SetToolTip(this, folded && i >= 0 ? LabelOf(i) : null);
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hot = -1;
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            Pick(IndexAt(e.Location));
            base.OnMouseClick(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys k = keyData & Keys.KeyCode;
            return k == Keys.Up || k == Keys.Down || k == Keys.Enter || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Up) { MoveCursor(-1); e.Handled = true; }
            else if (e.KeyCode == Keys.Down) { MoveCursor(1); e.Handled = true; }
            else if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { Pick(cursor); e.Handled = true; }
            base.OnKeyDown(e);
        }

        // The arrow keys move the cursor; a screen reader hears the item it is on.
        void MoveCursor(int d)
        {
            cursor = Math.Max(0, Math.Min(items.Length - 1, cursor + d));
            Invalidate();
            if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.Focus, cursor);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            int s = SelectedIndex;
            if (s >= 0) cursor = s;
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void Dispose(bool disposing)
        {
            if (disposing) tip.Dispose();
            base.Dispose(disposing);
        }
    }

    // A field with a chevron that opens a menu, drawn like the customer filter. Greys out when it does not apply.
    public class ShellDrop : FlatControl
    {
        public int MinWidth;
        // The range button carries the accent, as the mockup does.
        public bool Accented;

        public ShellDrop(string text)
        {
            Text = text;
            AccessibleRole = AccessibleRole.ButtonDropDown;
            Cursor = Cursors.Hand;
            Height = Dpi.S(32);
            TabStop = true;
            Fit();
        }

        public void Fit()
        {
            Width = Math.Max(MinWidth, Dpi.S(12) + Draw.Measure(Text, Fonts.Ui).Width + Dpi.S(14) + Dpi.S(10) + Dpi.S(10));
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            Fit();
            Invalidate();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            TabStop = Enabled;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Card);
            bool on = Enabled;
            bool focus = on && Focused && ShowFocusCues;
            float w = focus ? 1.5f : 1f;
            RectangleF r = new RectangleF(w / 2, w / 2, Width - w - 0.5f, Height - w - 0.5f);
            Color fill = !on ? T.Bg : Accented ? Theme.Mix(T.Field, T.Accent, T.IsDark ? 0.18f : 0.1f) : down ? T.Pressed : hover ? Theme.Mix(T.Field, T.Hover, 0.8f) : T.Field;
            Shapes.Fill(g, r, Dpi.S(8), fill);
            Shapes.Stroke(g, r, Dpi.S(8), focus ? T.Accent : !on ? T.Divider : Accented ? T.Accent : hover ? T.Text3 : T.FieldStroke, w);
            Color fg = on ? T.Text : T.Text3;
            int cw = Dpi.S(10);
            Draw.Text(g, Text, Accented && on ? Fonts.UiSemibold : Fonts.Ui, new Rectangle(Dpi.S(12), 0, Width - Dpi.S(12) - cw - Dpi.S(20), Height), fg, Draw.Line);
            float cx = Width - Dpi.S(12) - cw / 2f, cy = Height / 2f;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (Pen p = new Pen(on ? T.Text2 : T.Text3, Math.Max(1.25f, Dpi.S(1.5f))))
            {
                p.StartCap = p.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                p.LineJoin = System.Drawing.Drawing2D.LineJoin.Round;
                g.DrawLines(p, new PointF[] { new PointF(cx - cw / 2f, cy - cw / 4f), new PointF(cx, cy + cw / 4f), new PointF(cx + cw / 2f, cy - cw / 4f) });
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter || e.KeyCode == Keys.Down) { OnClick(EventArgs.Empty); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    }

    // The time range of the top bar. A change is for this session only.
    public sealed class RangeButton : ShellDrop
    {
        readonly ViewState view;
        readonly Func<Theme> theme;

        public RangeButton(ViewState view, Func<Theme> theme) : base(view.Range.Label)
        {
            this.view = view;
            this.theme = theme;
            Accented = true;
            MinWidth = Dpi.S(150);
            Fit();
            AccessibleName = "Time range";
            view.RangeChanged += Changed;
            Click += Safe.Wrap(delegate { Menu().Show(this, new Point(0, Height)); });
        }

        void Changed(object sender, EventArgs e)
        {
            Text = view.Range.Label;
        }

        public ContextMenuStrip Menu()
        {
            ContextMenuStrip m = Menus.New(theme());
            foreach (TimeRange r in TimeRange.All)
            {
                TimeRange pick = r;
                Menus.Add(m, pick.Label, delegate { view.SetRange(pick); }).Checked = pick == view.Range;
            }
            return m;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) view.RangeChanged -= Changed;
            base.Dispose(disposing);
        }
    }

    // The customer filter of the top bar. It filters what the pages show and never changes the customer in use.
    public sealed class CustomerButton : ShellDrop
    {
        public const string AllText = "All customers";
        readonly ViewState view;
        readonly Func<Theme> theme;

        public CustomerButton(ViewState view, Func<Theme> theme) : base(AllText)
        {
            this.view = view;
            this.theme = theme;
            MinWidth = Dpi.S(150);
            Fit();
            AccessibleName = "Customer";
            view.CustomerChanged += Changed;
            Click += Safe.Wrap(delegate { Menu().Show(this, new Point(0, Height)); });
        }

        void Changed(object sender, EventArgs e)
        {
            Text = view.Customer ?? AllText;
        }

        public static List<string> Names()
        {
            List<string> l = new List<string>();
            try { foreach (Customer c in CustomerUi.Book.All) if (!string.IsNullOrEmpty(c.Name)) l.Add(c.Name); }
            catch (Exception) { }
            return l;
        }

        public ContextMenuStrip Menu()
        {
            ContextMenuStrip m = Menus.New(theme());
            Menus.Add(m, AllText, delegate { view.SetCustomer(null); }).Checked = view.Customer == null;
            List<string> names = Names();
            if (names.Count > 0) Menus.Separator(m);
            foreach (string c in names)
            {
                string name = c;
                Menus.Add(m, name, delegate { view.SetCustomer(name); }).Checked = string.Equals(view.Customer, name, StringComparison.OrdinalIgnoreCase);
            }
            return m;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) view.CustomerChanged -= Changed;
            base.Dispose(disposing);
        }
    }

    // The bar over every page of the new layout: Back and Forward, search, the customer, the range and a summary.
    public sealed class ShellTopBar : Panel, IThemed
    {
        public readonly FlatButton Back = new FlatButton("", Glyphs2.Back);
        public readonly FlatButton Forward = new FlatButton("", "");
        public readonly HeaderSearch Search = new HeaderSearch();
        public readonly CustomerButton Customer;
        public readonly RangeButton Range;
        readonly ToolTip tip = new ToolTip();
        Theme theme = Theme.Light();
        string sumA = "", sumB = "";
        Rectangle sumRect = Rectangle.Empty;

        public ShellTopBar(ViewState view, Func<Theme> themeOf)
        {
            Dock = DockStyle.Top;
            Height = Dpi.S(52);
            Visible = false;
            DoubleBuffered = true;
            AccessibleName = "Top bar";
            Customer = new CustomerButton(view, themeOf);
            Range = new RangeButton(view, themeOf);
            if (Fonts.Icons == null) { Back.Text = "‹"; Forward.Text = "›"; }
            foreach (FlatButton b in new FlatButton[] { Back, Forward }) { b.Quiet = true; b.Compact = true; b.AutoWidth(); }
            Back.AccessibleName = "Back";
            Forward.AccessibleName = "Forward";
            tip.SetToolTip(Back, "Back (Alt+Left, or the mouse back button)");
            tip.SetToolTip(Forward, "Forward (Alt+Right)");
            Controls.Add(Back);
            Controls.Add(Forward);
            Controls.Add(Search);
            Controls.Add(Customer);
            Controls.Add(Range);
            // Both buttons are as wide as their text: another customer or range moves what is beside it.
            Customer.SizeChanged += delegate { Place(); };
            Range.SizeChanged += delegate { Place(); };
            Place();
        }

        // The summary at the right: "6 deploying" and, in red, "3 need attention".
        public void SetSummary(string a, string b)
        {
            a = a ?? "";
            b = b ?? "";
            if (a == sumA && b == sumB) return;
            sumA = a;
            sumB = b;
            Place();
            Invalidate();
        }

        public string SummaryText { get { return sumB.Length == 0 ? sumA : sumA + " · " + sumB; } }

        // A page that shows one device, or settings, has no range or customer to filter by.
        public void SetUses(bool range, bool customer, string rangeTip, string customerTip)
        {
            Range.Enabled = range;
            Customer.Enabled = customer;
            tip.SetToolTip(Range, range ? "The time range of this page" : rangeTip);
            tip.SetToolTip(Customer, customer ? "Show one customer, or all of them" : customerTip);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Place();
        }

        // The search shrinks first, then the summary goes.
        void Place()
        {
            if (Search == null || Range == null) return;
            int pad = Dpi.S(16), gap = Dpi.S(8), h = Dpi.S(32), y = (Height - h) / 2;
            int x = pad;
            Back.SetBounds(x, (Height - Back.Height) / 2, Back.Width, Back.Height);
            x = Back.Right + Dpi.S(2);
            Forward.SetBounds(x, (Height - Forward.Height) / 2, Forward.Width, Forward.Height);
            x = Forward.Right + gap + Dpi.S(4);
            int right = Width - pad;
            Range.Location = new Point(right - Range.Width, y);
            Customer.Location = new Point(Range.Left - gap - Customer.Width, y);
            int sumW = sumA.Length + sumB.Length == 0 ? 0 : Draw.Measure(SummaryText, Fonts.Ui).Width + Dpi.S(8);
            int minSearch = Dpi.S(140), maxSearch = Dpi.S(420);
            int room = Customer.Left - gap - x;
            bool showSum = sumW > 0 && room - sumW - gap >= minSearch;
            if (showSum) room -= sumW + gap;
            int sw = Math.Max(Dpi.S(60), Math.Min(maxSearch, room));
            Search.SetBounds(x, (Height - Dpi.S(28)) / 2, sw, Dpi.S(28));
            sumRect = showSum ? new Rectangle(Search.Right + gap, 0, sumW, Height) : Rectangle.Empty;
            // The summary sits left of the customer button, so a wide window keeps it near the search.
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(theme.Bg);
            using (Pen p = new Pen(theme.Divider)) g.DrawLine(p, 0, Height - 1, Width, Height - 1);
            if (sumRect.IsEmpty) return;
            Rectangle r = sumRect;
            int wa = sumA.Length > 0 ? Draw.Measure(sumA, Fonts.Ui).Width : 0;
            if (sumA.Length > 0) Draw.Text(g, sumA, Fonts.Ui, new Rectangle(r.X, r.Y, wa + Dpi.S(4), r.Height), theme.Text2, Draw.Line);
            if (sumB.Length > 0)
            {
                string t = (sumA.Length > 0 ? "· " : "") + sumB;
                Draw.Text(g, t, Fonts.Ui, new Rectangle(r.X + wa + Dpi.S(6), r.Y, Math.Max(0, r.Width - wa - Dpi.S(6)), r.Height), theme.ErrFg, Draw.Line);
            }
        }

        public void ApplyTheme(Theme t)
        {
            theme = t;
            BackColor = t.Bg;
            ForeColor = t.Text;
            foreach (Control c in Controls) { IThemed th = c as IThemed; if (th != null) th.ApplyTheme(t); }
            Invalidate(true);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) tip.Dispose();
            base.Dispose(disposing);
        }
    }
}
