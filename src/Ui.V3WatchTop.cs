namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Drawing.Drawing2D;
    using System.Windows.Forms;

    // A small chevron button that folds or shows a part of the page. Up: the part is open, a click folds it.
    public sealed class V3FoldChevron : FlatControl
    {
        public bool Up = true;
        readonly ToolTip tip = new ToolTip();

        public V3FoldChevron()
        {
            Cursor = Cursors.Hand;
            TabStop = true;
            AccessibleRole = AccessibleRole.PushButton;
            Size = new Size(Dpi.S(28), Dpi.S(28));
            Disposed += delegate { tip.Dispose(); };
        }

        public void SetTip(string text)
        {
            tip.SetToolTip(this, text);
            AccessibleName = text;
        }

        protected override bool IsInputKey(Keys keyData)
        {
            return (keyData & Keys.KeyCode) == Keys.Enter || (keyData & Keys.KeyCode) == Keys.Space || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { e.Handled = true; OnClick(EventArgs.Empty); }
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            if (hover || Focused) Shapes.Fill(g, r, Dpi.S(8), hover ? T.Hover : Theme.Mix(T.Card, T.Accent, 0.12f));
            float cx = Width / 2f, cy = Height / 2f, w = Dpi.S(5), h = Dpi.S(3);
            PointF a = Up ? new PointF(cx - w, cy + h / 2) : new PointF(cx - w, cy - h / 2);
            PointF b = Up ? new PointF(cx, cy - h) : new PointF(cx, cy + h);
            PointF c = Up ? new PointF(cx + w, cy + h / 2) : new PointF(cx + w, cy - h / 2);
            using (Pen p = new Pen(T.Text2, 1.6f)) { p.LineJoin = LineJoin.Round; p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; g.DrawLines(p, new PointF[] { a, b, c }); }
            if (Focused) Shapes.Stroke(g, r, Dpi.S(8), T.Accent, 1.5f);
        }
    }

    // The phases in one slim row inside one card: a dot, the name, "16/18" and a thin bar. It never wraps. A click selects the phase.
    public sealed class V3PhaseStrip : FlatControl
    {
        public readonly List<WatchSummary.StripCell> Cells = new List<WatchSummary.StripCell>();
        public string Selected;
        public event Action<string> Clicked;
        int focus = -1, hot = -1;
        readonly ToolTip tip = new ToolTip();

        public V3PhaseStrip()
        {
            TabStop = true;
            AccessibleRole = AccessibleRole.List;
            AccessibleName = "Phases";
            Disposed += delegate { tip.Dispose(); };
        }

        public static int StripHeight { get { return Dpi.S(44); } }
        static int Gap { get { return Dpi.S(6); } }
        static int Min { get { return Dpi.S(72); } }
        static int Pad { get { return Dpi.S(8); } }

        public void SetCells(List<WatchSummary.StripCell> l)
        {
            Cells.Clear();
            if (l != null) Cells.AddRange(l);
            List<string> names = new List<string>();
            foreach (WatchSummary.StripCell c in Cells) names.Add(c.Tip);
            AccessibleName = "Phases: " + string.Join("; ", names.ToArray());
            Invalidate();
        }

        Rectangle CellRect(int k, int[] widths)
        {
            int x = Pad;
            for (int j = 0; j < k; j++) x += widths[j] + Gap;
            return new Rectangle(x, Dpi.S(4), widths[k], Height - Dpi.S(8));
        }

        // Equal cells while every name fits; else the room goes to the names that need it, the phase that runs first.
        int[] Widths()
        {
            int[] need = new int[Cells.Count];
            int keep = -1;
            for (int k = 0; k < Cells.Count; k++)
            {
                WatchSummary.StripCell c = Cells[k];
                need[k] = Dpi.S(16) + Dpi.S(8) + Dpi.S(6) + Draw.Measure(c.Name ?? "", Fonts.SmallSemibold).Width + Dpi.S(6) + Draw.Measure(c.Count ?? "", Fonts.Small).Width + Dpi.S(8);
                if (c.Current && keep < 0) keep = k;
            }
            return WatchSummary.StripWidths(need, Math.Max(0, Width - Pad * 2), Gap, Min, keep);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Bg);
            RectangleF card = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Shapes.Fill(g, card, Dpi.S(12), T.Card);
            Shapes.Stroke(g, card, Dpi.S(12), T.Divider, 1f);
            if (Cells.Count == 0) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int[] ws = Widths();
            for (int k = 0; k < Cells.Count; k++)
            {
                WatchSummary.StripCell c = Cells[k];
                Rectangle r = CellRect(k, ws);
                if (r.X >= Width - 2) break;
                bool sel = c.Key == Selected;
                Color col = V3Look.Watch(T, c.Level);
                Color fill = sel ? Theme.Mix(T.Card, T.Accent, T.IsDark ? 0.16f : 0.08f) : k == hot ? Theme.Mix(T.Card, T.Hover, 0.8f) : T.Card;
                RectangleF rf = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1.5f, r.Height - 1.5f);
                Shapes.Fill(g, rf, Dpi.S(8), fill);
                if (c.Current) Shapes.Stroke(g, rf, Dpi.S(8), T.Accent, 1.5f);
                int x = r.X + Dpi.S(8), w = r.Width - Dpi.S(16);
                int ds = Dpi.S(8), lineH = Fonts.SmallSemibold.Height;
                int y = Dpi.S(8) - 1;
                using (SolidBrush b = new SolidBrush(col)) g.FillEllipse(b, x, y + (lineH - ds) / 2, ds, ds);
                int cw = 0;
                // The count shows in a wide cell, and in a narrow one whose short name leaves room for it.
                int countW = Draw.Measure(c.Count, Fonts.Small).Width + Dpi.S(4);
                if (r.Width >= Dpi.S(56) + countW || Dpi.S(16) + ds + Dpi.S(6) + Draw.Measure(c.Name ?? "", Fonts.SmallSemibold).Width + Dpi.S(6) + countW <= r.Width) cw = countW;
                int nx = x + ds + Dpi.S(6);
                int nameW = Math.Max(0, x + w - cw - nx);
                Draw.Text(g, Fit.Text(c.Name, Fonts.SmallSemibold, nameW), Fonts.SmallSemibold, new Rectangle(nx, y, nameW, lineH), T.Text, Draw.Line);
                if (cw > 0) Draw.Text(g, c.Count, Fonts.Small, new Rectangle(x + w - cw, y, cw, lineH), T.Text3, Draw.Line | TextFormatFlags.Right);
                int by = Dpi.S(30), bh = Dpi.S(4);
                Color track = Theme.Mix(fill, T.Text3, 0.35f);
                Shapes.Fill(g, new RectangleF(x, by, w, bh), Dpi.S(2), track);
                float fw = (float)(w * Math.Max(0, Math.Min(100, c.Percent)) / 100.0);
                Color bar = c.Level == WatchHead.Bad ? T.ErrFg : c.Current ? T.Accent : col;
                if (fw >= bh) Shapes.Fill(g, new RectangleF(x, by, fw, bh), Dpi.S(2), bar);
                else if (fw > 0) using (SolidBrush b = new SolidBrush(bar)) g.FillRectangle(b, x, by, fw, bh);
                if (Focused && k == focus) Shapes.Stroke(g, new RectangleF(r.X + 1.5f, r.Y + 1.5f, r.Width - 3.5f, r.Height - 3.5f), Dpi.S(7), T.Accent, 1f);
            }
        }

        int At(Point p)
        {
            int[] ws = Widths();
            for (int k = 0; k < Cells.Count; k++) if (CellRect(k, ws).Contains(p)) return k;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int k = At(e.Location);
            Cursor = k >= 0 ? Cursors.Hand : Cursors.Default;
            if (k != hot)
            {
                hot = k;
                tip.SetToolTip(this, k >= 0 ? Cells[k].Tip : "");
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hot = -1;
            Invalidate();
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
            if (k < 0 || k >= Cells.Count) return;
            string key = Cells[k].Key;
            Safe.Run(delegate { if (Clicked != null) Clicked(key); });
        }

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Left: case Keys.Right: case Keys.Home: case Keys.End: case Keys.Enter: return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (Cells.Count == 0) return;
            int k = focus < 0 ? 0 : focus;
            switch (e.KeyCode)
            {
                case Keys.Left: k = Math.Max(0, k - 1); break;
                case Keys.Right: k = Math.Min(Cells.Count - 1, k + 1); break;
                case Keys.Home: k = 0; break;
                case Keys.End: k = Cells.Count - 1; break;
                case Keys.Enter: e.Handled = true; Pick(k); return;
                default: return;
            }
            e.Handled = true;
            focus = k;
            Invalidate();
        }

        protected override void OnGotFocus(EventArgs e)
        {
            if (focus < 0 && Cells.Count > 0) focus = 0;
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    }

    // The folded top: head card and phase strip as one bar. A small ring, one line of words, the buttons that fit and the chevron.
    public sealed class V3FoldBar : FlatControl
    {
        public readonly V3FoldChevron Chevron = new V3FoldChevron();
        readonly List<FlatButton> buttons = new List<FlatButton>();
        string text = "";
        double progress;
        int level;
        bool noNumber;

        public V3FoldBar()
        {
            TabStop = false;
            AccessibleRole = AccessibleRole.Grouping;
            AccessibleName = "Deployment";
            Chevron.Up = false;
            Chevron.SetTip("Show the top");
            Controls.Add(Chevron);
        }

        public static int BarHeight { get { return Dpi.S(52); } }

        public void SetButtons(params FlatButton[] list)
        {
            buttons.Clear();
            buttons.AddRange(list);
        }

        public override void ApplyTheme(Theme t)
        {
            base.ApplyTheme(t);
            Chevron.ApplyTheme(t);
        }

        public void Set(V3WatchState w)
        {
            if (w == null || w.S == null)
            {
                text = "Nothing to watch yet";
                progress = 0; noNumber = true; level = WatchHead.Quiet;
            }
            else
            {
                HeroText words = w.Words ?? new HeroText();
                noNumber = words.NoNumber || words.NoPercent;
                text = WatchSummary.FoldLine(w.S, w.Overall, w.Progress, words, w.Elapsed);
                progress = Math.Max(0, Math.Min(1, w.Progress));
                level = WatchHead.OverallLevel(w.S, w.Overall, words.NoNumber);
            }
            AccessibleName = text;
            Invalidate();
        }

        int TextX { get { return Dpi.S(16) + Dpi.S(28) + Dpi.S(12); } }

        // Places the chevron and the buttons that fit, the main one first. The rest are hidden.
        public void Relay(bool[] wanted)
        {
            if (Width <= 0) return;
            int gap = Dpi.S(8), bh = Dpi.S(32);
            Chevron.SetBounds(Width - Dpi.S(12) - Chevron.Width, (Height - Chevron.Height) / 2, Chevron.Width, Chevron.Height);
            int avail = Width - TextX - Dpi.S(180) - Dpi.S(12) - Chevron.Width - gap;
            // Priority: ticket, logs, share, diagnostics; the list is in the order of the card: ticket, share, logs, diag.
            int[] prio = new int[] { 0, 2, 1, 3 };
            bool[] show = new bool[buttons.Count];
            int used = 0;
            foreach (int k in prio)
            {
                if (k >= buttons.Count || !wanted[k]) continue;
                int need = buttons[k].Width + (used > 0 ? gap : 0);
                if (used + need > avail) continue;
                used += need;
                show[k] = true;
            }
            int x = Width - Dpi.S(12) - Chevron.Width - gap - used;
            for (int k = 0; k < buttons.Count; k++)
            {
                FlatButton b = buttons[k];
                b.Visible = show[k];
                if (!show[k]) continue;
                b.SetBounds(x, (Height - bh) / 2, b.Width, bh);
                x += b.Width + gap;
            }
            textRight = Width - Dpi.S(12) - Chevron.Width - gap - (used > 0 ? used + gap : 0);
            Invalidate();
        }

        int textRight;

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Bg);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Shapes.Fill(g, r, Dpi.S(14), T.Card);
            Shapes.Stroke(g, r, Dpi.S(14), level == WatchHead.Bad ? T.ErrFg : T.Divider, 1f);
            Color ac = V3Look.Watch(T, level);
            int rs = Dpi.S(28);
            RectangleF rr = new RectangleF(Dpi.S(16), (Height - rs) / 2f, rs, rs);
            Hero.Ring(g, rr, noNumber ? 0 : progress, Dpi.S(4), ac, Theme.Mix(T.Card, T.Text3, 0.35f));
            int tx = TextX;
            int tw = Math.Max(0, (textRight > 0 ? textRight : Width - Dpi.S(60)) - tx);
            Draw.Text(g, text, Fonts.UiSemibold, new Rectangle(tx, 0, tw, Height), T.Text, Draw.Line);
        }
    }

    // The top of Watch: the head card and the phase strip, or one folded bar of 52 px when the user folded it.
    public sealed class V3WatchTop : Panel, IThemed
    {
        readonly V3WatchCard card = new V3WatchCard();
        readonly V3PhaseStrip strip = new V3PhaseStrip();
        readonly V3FoldBar bar = new V3FoldBar();
        public readonly FlatButton bTicket, bShare, bLogs, bDiag;
        public event Action<string> PhaseClicked;
        public event Action FoldToggled;
        bool folded;
        bool wantShare, wantDiag;
        V3WatchState last;
        int cardH;

        public V3WatchTop()
        {
            bTicket = card.bTicket;
            bShare = card.bShare;
            bLogs = card.bLogs;
            bDiag = card.bDiag;
            bar.SetButtons(bTicket, bShare, bLogs, bDiag);
            bar.Visible = false;
            Controls.Add(card);
            Controls.Add(strip);
            Controls.Add(bar);
            strip.Clicked += delegate (string key) { if (PhaseClicked != null) PhaseClicked(key); };
            card.FoldClicked += RaiseFoldToggled;
            bar.Chevron.Click += delegate { RaiseFoldToggled(); };
        }

        void RaiseFoldToggled() { if (FoldToggled != null) FoldToggled(); }

        public bool Folded
        {
            get { return folded; }
            set
            {
                if (folded == value) return;
                folded = value;
                if (folded)
                {
                    foreach (FlatButton b in new FlatButton[] { bTicket, bShare, bLogs, bDiag }) bar.Controls.Add(b);
                    bar.Controls.SetChildIndex(bar.Chevron, 0);
                }
                else
                {
                    foreach (FlatButton b in new FlatButton[] { bTicket, bShare, bLogs, bDiag }) card.Controls.Add(b);
                    bTicket.Visible = bLogs.Visible = true;
                    bShare.Visible = wantShare;
                    bDiag.Visible = wantDiag;
                }
                card.Visible = !folded;
                strip.Visible = !folded && strip.Cells.Count > 0;
                bar.Visible = folded;
                if (!folded && last != null) card.Set(last);
                if (last != null) bar.Set(last);
            }
        }

        public string SelectedPhase
        {
            get { return strip.Selected; }
            set { strip.Selected = value; strip.Invalidate(); }
        }

        public void Set(V3WatchState w)
        {
            last = w;
            wantShare = w != null && w.S != null && w.LiveShown;
            wantDiag = w != null && w.S != null && w.DiagShown;
            card.Set(w);
            bar.Set(w);
            strip.SetCells(w == null || w.S == null ? null : WatchSummary.Strip(w.S, w.NowUtc));
            if (folded) RelayBar();
        }

        void RelayBar()
        {
            bTicket.Visible = bLogs.Visible = true;
            bar.Relay(new bool[] { true, wantShare, true, wantDiag });
        }

        public int Measure(int width)
        {
            int gap = Dpi.S(12);
            if (folded)
            {
                int bh = V3FoldBar.BarHeight;
                bar.SetBounds(0, 0, width, bh);
                RelayBar();
                return bh;
            }
            cardH = card.Measure(width);
            card.SetBounds(0, 0, width, cardH);
            int sh = V3PhaseStrip.StripHeight;
            strip.Visible = strip.Cells.Count > 0;
            int h = cardH;
            if (strip.Cells.Count > 0)
            {
                strip.SetBounds(0, cardH + gap, width, sh);
                h += gap + sh;
            }
            return h;
        }

        public void ApplyTheme(Theme t)
        {
            BackColor = t.Bg;
            card.ApplyTheme(t);
            strip.ApplyTheme(t);
            bar.ApplyTheme(t);
        }
    }
}
