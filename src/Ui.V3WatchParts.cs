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
        double progress;
        int level;
        bool noNumber;
        readonly Hero.Glide glide;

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
        }

        public override void ApplyTheme(Theme t)
        {
            base.ApplyTheme(t);
            foreach (FlatButton b in new FlatButton[] { bTicket, bShare, bLogs, bDiag }) b.ApplyTheme(t);
        }

        public void Set(V3WatchState w)
        {
            if (w == null || w.S == null)
            {
                kicker = "";
                title = "Nothing to watch yet";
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
            kicker = noNumber ? (words.StateWords ?? "").ToUpperInvariant() : WatchHead.Kicker(o, w.Elapsed);
            if (noNumber)
            {
                title = words.Lead;
                line = (words.Details.Length > 0 ? words.Details[0] : "") + (words.Foot != null ? " " + words.Foot : "");
            }
            else
            {
                title = WatchHead.Title(s, o);
                line = WatchHead.Line(s, o);
                if (o == State.Installing && words.Lead.Length > 0) line += " " + words.Lead + (words.Details.Length > 0 ? ", " + words.Details[0] : "") + ".";
            }
            progress = Math.Max(0, Math.Min(1, w.Progress));
            glide.To(progress);
            level = WatchHead.OverallLevel(o, noNumber);
            bTicket.Enabled = s.Items.Count > 0 || !string.IsNullOrEmpty(s.User);
            bShare.Visible = w.LiveShown;
            bDiag.Visible = w.DiagShown;
            Relay();
            Invalidate();
        }

        static int Pad { get { return Dpi.S(20); } }
        static int RingSize { get { return Dpi.S(96); } }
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
            int w = width - Pad * 2 - RingSize - Dpi.S(24);
            if (Wide(width)) w -= Dpi.S(380) + Dpi.S(24);
            return Math.Max(Dpi.S(160), w);
        }

        int TextHeight(int width)
        {
            int tw = TextWidth(width);
            int h = Fonts.SmallSemibold.Height + Dpi.S(4) + Draw.WrapHeight(title, Fonts.Display, tw) + Dpi.S(6) + Draw.WrapHeight(line, Fonts.Ui, tw);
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
            List<FlatButton> bs = VisibleButtons();
            if (bs.Count == 0 || Width <= 0) return;
            int gap = Dpi.S(8), bh = Dpi.S(40);
            int cols = 2;
            int areaW, x0, y0;
            if (Wide(Width))
            {
                areaW = Dpi.S(380);
                x0 = Width - Pad - areaW;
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
            Hero.Ring(g, rr, noNumber ? 0 : glide.Value, Dpi.S(9), ac, Theme.Mix(T.Card, T.Text3, 0.35f));
            string pct = noNumber ? "\u2013" : ((int)Math.Round(glide.Value * 100)).ToString() + "%";
            Draw.Text(g, pct, Hero.Number(T), Rectangle.Round(rr), T.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            int x = Pad + Dpi.S(4) + rs + Dpi.S(24), tw = TextWidth(Width);
            int th = TextHeight(Width);
            int y = Wide(Width) ? Math.Max(Pad, (Height - th) / 2) : Pad;
            Draw.Text(g, kicker, Fonts.SmallSemibold, new Rectangle(x, y, tw, Fonts.SmallSemibold.Height + 2), ac, Draw.Line);
            y += Fonts.SmallSemibold.Height + Dpi.S(4);
            int hh = Draw.WrapHeight(title, Fonts.Display, tw);
            Draw.Text(g, title, Fonts.Display, new Rectangle(x, y, tw, hh), T.Text, Draw.Wrap);
            y += hh + Dpi.S(6);
            Draw.Text(g, line, Fonts.Ui, new Rectangle(x, y, tw, Draw.WrapHeight(line, Fonts.Ui, tw) + 2), T.Text2, Draw.Wrap);
        }
    }

    // The phases in a row of small cards: a dot, the name, "14 of 15 \u00b7 21 min" and a thin bar. A click selects the phase.
    public sealed class V3PhaseCards : FlatControl
    {
        public readonly List<WatchHead.PhaseCard> Items = new List<WatchHead.PhaseCard>();
        public string Selected;
        public event Action<string> Clicked;
        int focus = -1;
        readonly HoverFade fade;

        public V3PhaseCards()
        {
            TabStop = true;
            AccessibleRole = AccessibleRole.List;
            AccessibleName = "Phases";
            fade = new HoverFade(this);
        }

        static int Gap { get { return Dpi.S(8); } }
        static int CardH { get { return Dpi.S(14) * 2 + Fonts.UiSemibold.Height + Dpi.S(4) + Fonts.Small.Height + Dpi.S(10) + Dpi.S(4); } }

        int Cols(int width)
        {
            int n = Math.Max(1, Items.Count);
            int fit = Math.Max(1, (width + Gap) / (Dpi.S(150) + Gap));
            return Math.Min(n, Math.Min(6, fit));
        }

        public int Measure(int width)
        {
            if (Items.Count == 0) return 0;
            int cols = Cols(width);
            int rows = (Items.Count + cols - 1) / cols;
            return rows * CardH + (rows - 1) * Gap;
        }

        Rectangle CardRect(int k)
        {
            int cols = Cols(Width);
            int cw = (Width - Gap * (cols - 1)) / cols;
            int col = k % cols, x = col * (cw + Gap);
            return new Rectangle(x, (k / cols) * (CardH + Gap), col == cols - 1 ? Width - x : cw, CardH);
        }

        public void SetItems(List<WatchHead.PhaseCard> l)
        {
            Items.Clear();
            if (l != null) Items.AddRange(l);
            List<string> names = new List<string>();
            foreach (WatchHead.PhaseCard c in Items) names.Add(c.Name + ", " + c.Sub);
            AccessibleName = "Phases: " + string.Join("; ", names.ToArray());
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Bg);
            for (int k = 0; k < Items.Count; k++)
            {
                WatchHead.PhaseCard c = Items[k];
                Rectangle r = CardRect(k);
                Color col = V3Look.Watch(T, c.Level);
                bool sel = c.Key == Selected;
                float lit = fade.Of(k);
                Color fill = Theme.Mix(sel ? Theme.Mix(T.Card, T.Accent, T.IsDark ? 0.12f : 0.06f) : T.Card, T.Hover, lit);
                Color line = c.Level == WatchHead.Bad ? T.ErrFg : sel ? T.Accent : T.Divider;
                V3Look.Card(g, r, T, fill, line);
                int x = r.X + Dpi.S(14), w = r.Width - Dpi.S(28), y = r.Y + Dpi.S(14);
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                int ds = Dpi.S(10);
                using (SolidBrush b = new SolidBrush(col)) g.FillEllipse(b, x, y + (Fonts.UiSemibold.Height - ds) / 2, ds, ds);
                Draw.Text(g, c.Name, Fonts.UiSemibold, new Rectangle(x + ds + Dpi.S(8), y, w - ds - Dpi.S(8), Fonts.UiSemibold.Height), T.Text, Draw.Line);
                y += Fonts.UiSemibold.Height + Dpi.S(4);
                Draw.Text(g, c.Sub, Fonts.Small, new Rectangle(x, y, w, Fonts.Small.Height + 2), T.Text3, Draw.Line);
                y += Fonts.Small.Height + Dpi.S(10);
                RectangleF track = new RectangleF(x, y, w, Dpi.S(4));
                Shapes.Fill(g, track, Dpi.S(2), Theme.Mix(fill, T.Text3, 0.35f));
                float fw = (float)(w * Math.Max(0, Math.Min(100, c.Percent)) / 100.0);
                if (fw >= Dpi.S(4)) Shapes.Fill(g, new RectangleF(x, y, fw, Dpi.S(4)), Dpi.S(2), col);
                else if (fw > 0) using (SolidBrush b = new SolidBrush(col)) g.FillRectangle(b, x, y, fw, Dpi.S(4));
                if (Focused && k == focus) V3Look.Focus(g, r, T);
            }
        }

        int At(Point p)
        {
            for (int k = 0; k < Items.Count; k++) if (CardRect(k).Contains(p)) return k;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int k = At(e.Location);
            Cursor = k >= 0 ? Cursors.Hand : Cursors.Default;
            fade.Set(k >= 0 ? (object)k : null);
            Invalidate();
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            fade.Set(null);
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            int k = e.Button == MouseButtons.Left ? At(e.Location) : -1;
            if (k >= 0) { focus = k; Pick(k); }
        }

        void Pick(int k)
        {
            if (k < 0 || k >= Items.Count) return;
            string key = Items[k].Key;
            Safe.Run(delegate { if (Clicked != null) Clicked(key); });
        }

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Left: case Keys.Right: case Keys.Up: case Keys.Down: case Keys.Home: case Keys.End: case Keys.Enter: return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (Items.Count == 0) return;
            int cols = Cols(Width), k = focus < 0 ? 0 : focus;
            switch (e.KeyCode)
            {
                case Keys.Left: k = Math.Max(0, k - 1); break;
                case Keys.Right: k = Math.Min(Items.Count - 1, k + 1); break;
                case Keys.Up: k = Math.Max(0, k - cols); break;
                case Keys.Down: k = Math.Min(Items.Count - 1, k + cols); break;
                case Keys.Home: k = 0; break;
                case Keys.End: k = Items.Count - 1; break;
                case Keys.Enter: e.Handled = true; Pick(k); return;
                default: return;
            }
            e.Handled = true;
            focus = k;
            Invalidate();
        }

        protected override void OnGotFocus(EventArgs e)
        {
            if (focus < 0 && Items.Count > 0) focus = 0;
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    }

    // The tabs over the list: Items 68, Timeline 164, Gantt, Findings 2, Session.
    public sealed class V3WatchTabs : FlatControl
    {
        readonly List<string> names = new List<string>();
        int selected;
        public event EventHandler SelectedChanged;
#pragma warning disable 0067
        public event Action ExpandAllClicked, CollapseAllClicked;
        public event Action<bool> RowsChanged;
#pragma warning restore 0067
        public bool ToolsShown, Compact;

        public V3WatchTabs()
        {
            TabStop = true;
            AccessibleRole = AccessibleRole.PageTabList;
            AccessibleName = "View";
            Height = Dpi.S(56);
        }

        public int Selected
        {
            get { return selected; }
            set
            {
                if (value == selected || value < 0 || value >= names.Count) return;
                selected = value;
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
            Invalidate();
        }

        public void Follow(int index)
        {
            if (index < 0 || index >= names.Count || index == selected) return;
            selected = index;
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

    // The items of the deployment, in their phases: an icon tile, the name, what it is, a state chip and the time.
    public sealed class V3ItemList : Panel, IThemed
    {
        public sealed class Entry
        {
            public string Phase, PhaseKey, PhaseLine;
            public WatchHead.ItemRow Row;
            public WatchGroup Group;
            public string GroupKey;
        }

        sealed class Canvas : FlatControl
        {
            public V3ItemList Owner;

            public Canvas()
            {
                TabStop = true;
                AccessibleRole = AccessibleRole.List;
                AccessibleName = "Items";
            }

            public Theme Th { get { return T; } }

            protected override void OnPaint(PaintEventArgs e) { Owner.PaintRows(e.Graphics, e.ClipRectangle, this); }
            protected override void OnMouseMove(MouseEventArgs e) { Owner.HoverAt(e.Location, this); base.OnMouseMove(e); }
            protected override void OnMouseLeave(EventArgs e) { Owner.HoverEnd(this); base.OnMouseLeave(e); }
            protected override void OnMouseClick(MouseEventArgs e) { base.OnMouseClick(e); if (e.Button == MouseButtons.Left) Owner.ClickAt(e.Location); }
            protected override bool IsInputKey(Keys k) { return Owner.InputKey(k) || base.IsInputKey(k); }
            protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); Owner.Key(e); }
            protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
            protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
            public bool Focus2 { get { return Focused; } }
        }

        readonly Canvas canvas = new Canvas();
        readonly List<Entry> entries = new List<Entry>();
        readonly List<int> tops = new List<int>();
        string selectedKey;
        int hoverIndex = -1;
        public string EmptyText = "No items yet.";
        public event Action<string> SelectionChanged;
#pragma warning disable 0067
        public event Action FoldsChanged;
#pragma warning restore 0067
        readonly Dictionary<string, bool> chosen = new Dictionary<string, bool>();
        public bool Compact;
        public Dictionary<string, bool> Chosen { get { return chosen; } }
        public void SetChosen(IDictionary<string, bool> c) { chosen.Clear(); if (c != null) foreach (KeyValuePair<string, bool> k in c) chosen[k.Key] = k.Value; }
        public void OpenGroup(string key, bool scroll) { }
        public void ExpandAll() { }
        public void CollapseAll() { }
        Theme theme = Theme.Light();

        public V3ItemList()
        {
            AutoScroll = true;
            DoubleBuffered = true;
            canvas.Owner = this;
            canvas.Dock = DockStyle.Top;
            Controls.Add(canvas);
            ThemedScroll.Attach(this, delegate { return theme; });
            Resize += delegate { Relay(); };
        }

        static int HeadH { get { return Dpi.S(40); } }
        static int RowH { get { return Dpi.S(60); } }

        public string SelectedKey { get { return selectedKey; } }

        public void SetEntries(List<Entry> l, string select)
        {
            entries.Clear();
            if (l != null) entries.AddRange(l);
            if (select != null) selectedKey = select;
            if (selectedKey != null && IndexOfKey(selectedKey) < 0) selectedKey = null;
            Relay();
            canvas.Invalidate();
        }

        public void Select(string key, bool scroll)
        {
            if (key != null && IndexOfKey(key) < 0) return;
            selectedKey = key;
            canvas.Invalidate();
            if (scroll && key != null) ScrollTo(IndexOfKey(key));
        }

        int IndexOfKey(string key)
        {
            for (int k = 0; k < entries.Count; k++) if (entries[k].Row != null && entries[k].Row.Key == key) return k;
            return -1;
        }

        bool IsHead(int k)
        {
            return entries[k].Row == null;
        }

        int Total()
        {
            int y = 0;
            tops.Clear();
            for (int k = 0; k < entries.Count; k++) { tops.Add(y); y += IsHead(k) ? HeadH : RowH; }
            return y;
        }

        void Relay()
        {
            int total = Total();
            // Docked to the top: it takes the width the scroll bar leaves, so the list never scrolls sideways.
            canvas.Height = Math.Max(total, 1);
            AutoScrollMinSize = new Size(0, total);
            PerformLayout();
        }

        void ScrollTo(int k)
        {
            if (k < 0 || k >= tops.Count) return;
            int top = tops[k], h = IsHead(k) ? HeadH : RowH;
            int view = ClientSize.Height, y = -AutoScrollPosition.Y;
            if (top >= y && top + h <= y + view) return;
            // Out of sight: the row goes to the middle of the list.
            AutoScrollPosition = new Point(0, Math.Max(0, top - (view - h) / 2));
        }

        public void ScrollToSelected()
        {
            if (selectedKey != null) ScrollTo(IndexOfKey(selectedKey));
        }

        // Scrolls to the heading of a phase and selects its first failed item, or else its first item.
        public void SelectPhase(string phaseKey)
        {
            int head = -1, first = -1, failed = -1;
            for (int k = 0; k < entries.Count; k++)
            {
                if (entries[k].PhaseKey != phaseKey) continue;
                if (IsHead(k)) { head = k; continue; }
                if (first < 0) first = k;
                if (failed < 0 && entries[k].Row.Failed) failed = k;
            }
            int pick = failed >= 0 ? failed : first;
            if (head >= 0) AutoScrollPosition = new Point(0, tops[head]);
            if (pick >= 0) Choose(entries[pick].Row.Key);
        }

        public string PhaseOf(string key)
        {
            int k = IndexOfKey(key);
            return k < 0 ? null : entries[k].PhaseKey;
        }

        void Choose(string key)
        {
            if (key == selectedKey) return;
            selectedKey = key;
            canvas.Invalidate();
            Safe.Run(delegate { if (SelectionChanged != null) SelectionChanged(key); });
        }

        // ---------- painting ----------

        void PaintRows(Graphics g, Rectangle clip, Canvas c)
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
                int top = tops[k], h = IsHead(k) ? HeadH : RowH;
                if (top + h < clip.Top) continue;
                if (top > clip.Bottom) break;
                Entry en = entries[k];
                Rectangle r = new Rectangle(0, top, c.Width, h);
                if (IsHead(k))
                {
                    using (SolidBrush b = new SolidBrush(Theme.Mix(T.Card, T.CardAlt, 1f))) g.FillRectangle(b, r);
                    Draw.Text(g, en.Phase, Fonts.UiSemibold, new Rectangle(Dpi.S(16), top, r.Width - Dpi.S(32), h), T.Text, Draw.Line);
                    int lw = Draw.Measure(en.PhaseLine, Fonts.Small).Width + 2;
                    int nw = Draw.Measure(en.Phase, Fonts.UiSemibold).Width + Dpi.S(32);
                    if (r.Width - Dpi.S(16) - lw > nw) Draw.Text(g, en.PhaseLine, Fonts.Small, new Rectangle(r.Width - Dpi.S(16) - lw, top, lw, h), T.Text3, Draw.Line | TextFormatFlags.Right);
                    continue;
                }
                WatchHead.ItemRow row = en.Row;
                bool sel = row.Key == selectedKey;
                Color fill = row.Failed ? V3Look.Tint(T, T.Card, T.ErrFg, 0.14f, 0.07f) : T.Card;
                if (sel) fill = Theme.Mix(fill, T.Accent, T.IsDark ? 0.14f : 0.08f);
                else if (k == hoverIndex) fill = Theme.Mix(fill, T.Hover, 0.7f);
                using (SolidBrush b = new SolidBrush(fill)) g.FillRectangle(b, r);
                using (Pen p = new Pen(T.Divider)) g.DrawLine(p, 0, top, r.Width, top);
                if (sel) using (SolidBrush b = new SolidBrush(T.Accent)) g.FillRectangle(b, 0, top, Dpi.S(3), h);
                int ts = Dpi.S(32), x = Dpi.S(16);
                RectangleF tile = new RectangleF(x, top + (h - ts) / 2f, ts, ts);
                Shapes.Fill(g, tile, Dpi.S(8), Theme.Mix(T.Card, T.Text3, 0.18f));
                Draw.Text(g, row.Icon, Fonts.SmallSemibold, Rectangle.Round(tile), T.Text3, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                int right = r.Width - Dpi.S(16);
                int tw = Dpi.S(68);
                Draw.Text(g, row.Time, Fonts.Ui, new Rectangle(right - tw, top, tw, h), T.Text2, Draw.Line | TextFormatFlags.Right);
                right -= tw + Dpi.S(12);
                Color cc = V3Look.Watch(T, row.Level);
                int cw = Draw.Measure(row.Chip, Fonts.SmallSemibold).Width + Dpi.S(20);
                bool chipFits = r.Width > Dpi.S(380);
                if (chipFits)
                {
                    RectangleF chip = new RectangleF(right - cw, top + (h - Dpi.S(24)) / 2f, cw, Dpi.S(24));
                    Shapes.Fill(g, chip, Dpi.S(12), Theme.Mix(T.Card, cc, T.IsDark ? 0.22f : 0.14f));
                    Draw.Text(g, row.Chip, Fonts.SmallSemibold, Rectangle.Round(chip), cc, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                    right -= cw + Dpi.S(12);
                }
                int nx = x + ts + Dpi.S(12), nwid = Math.Max(Dpi.S(40), right - nx);
                int ny = top + (h - Fonts.UiSemibold.Height - Fonts.Small.Height - Dpi.S(2)) / 2;
                Draw.Text(g, row.Name, Fonts.UiSemibold, new Rectangle(nx, ny, nwid, Fonts.UiSemibold.Height), T.Text, Draw.Line);
                Draw.Text(g, row.Sub, Fonts.Small, new Rectangle(nx, ny + Fonts.UiSemibold.Height + Dpi.S(2), nwid, Fonts.Small.Height + 2), T.Text3, Draw.Line);
                if (c.Focus2 && sel) using (Pen p = new Pen(T.Accent, 2f)) g.DrawRectangle(p, 1, top + 1, r.Width - 3, h - 3);
            }
        }

        int At(Point p)
        {
            for (int k = 0; k < entries.Count; k++) if (p.Y >= tops[k] && p.Y < tops[k] + (IsHead(k) ? HeadH : RowH)) return k;
            return -1;
        }

        void HoverAt(Point p, Canvas c)
        {
            int k = At(p);
            c.Cursor = k >= 0 && !IsHead(k) ? Cursors.Hand : Cursors.Default;
            int h = k >= 0 && !IsHead(k) ? k : -1;
            if (h != hoverIndex) { hoverIndex = h; c.Invalidate(); }
        }

        void HoverEnd(Canvas c)
        {
            if (hoverIndex != -1) { hoverIndex = -1; c.Invalidate(); }
        }

        void ClickAt(Point p)
        {
            int k = At(p);
            if (k >= 0 && !IsHead(k)) Choose(entries[k].Row.Key);
        }

        bool InputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Up: case Keys.Down: case Keys.Home: case Keys.End: case Keys.PageUp: case Keys.PageDown: return true;
            }
            return false;
        }

        void Key(KeyEventArgs e)
        {
            int cur = selectedKey == null ? -1 : IndexOfKey(selectedKey);
            int step = 0, to = -2;
            switch (e.KeyCode)
            {
                case Keys.Up: step = -1; break;
                case Keys.Down: step = 1; break;
                case Keys.PageUp: step = -8; break;
                case Keys.PageDown: step = 8; break;
                case Keys.Home: to = 0; break;
                case Keys.End: to = entries.Count - 1; break;
                default: return;
            }
            e.Handled = true;
            int k = to != -2 ? to : cur < 0 ? 0 : cur + step;
            int dir = to == entries.Count - 1 && to != -2 ? -1 : step >= 0 ? 1 : -1;
            k = Math.Max(0, Math.Min(entries.Count - 1, k));
            while (k >= 0 && k < entries.Count && IsHead(k)) k += dir;
            if (k < 0 || k >= entries.Count) return;
            Choose(entries[k].Row.Key);
            ScrollTo(k);
        }

        public void ApplyTheme(Theme t)
        {
            theme = t;
            BackColor = t.Card;
            canvas.ApplyTheme(t);
            canvas.Invalidate();
        }

        public void FocusList()
        {
            canvas.Focus();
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
            TabStop = false;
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
            int h = Pad + Fonts.Small.Height + Dpi.S(4) + Draw.WrapHeight(info.Title, OvFonts.Section, HeadW(inner)) + Dpi.S(14);
            h += FactsH(inner);
            int a = BoxH("", WhatShown(), inner), b = BoxH("", info.Todo, inner);
            h += a + (a > 0 ? Dpi.S(14) : 0) + b + (b > 0 ? Dpi.S(14) : 0);
            return h + Dpi.S(40) + Pad;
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
            int y = Pad + Fonts.Small.Height + Dpi.S(4) + Draw.WrapHeight(info.Title, OvFonts.Section, HeadW(inner)) + Dpi.S(14);
            y += FactsH(inner);
            int a = BoxH("", WhatShown(), inner), b = BoxH("", info.Todo, inner);
            y += a + (a > 0 ? Dpi.S(14) : 0) + b + (b > 0 ? Dpi.S(14) : 0);
            int x = Pad, bh = Dpi.S(40), gap = Dpi.S(8);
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

        void PaintChevron(Graphics g, bool pointLeft)
        {
            Rectangle r = ChevRect();
            if (overChevron) Shapes.Fill(g, new RectangleF(r.X, r.Y, r.Width, r.Height), Dpi.S(8), T.CardAlt);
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
            y = PaintFacts(g, y, inner);
            y = Box(g, y, inner, "WHAT HAPPENED", WhatShown(), info.Bad ? T.ErrFg : T.Text3, info.Bad ? V3Look.Tint(T, T.Card, T.ErrFg, 0.20f, 0.10f) : T.CardAlt);
            Box(g, y, inner, "WHAT TO DO", info.Todo, T.OkFg, T.CardAlt);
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
