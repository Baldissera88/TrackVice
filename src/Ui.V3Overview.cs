namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Globalization;
    using System.Windows.Forms;

    // Drawing the new pages share: a card with a hairline, and the colour of a level (0 quiet, 1 good, 2 warning, 3 bad).
    public static class V3Look
    {
        public static Color Level(Theme t, int level)
        {
            return level == 1 ? t.OkFg : level == 2 ? t.WarnFg : level >= 3 ? t.ErrFg : t.Text3;
        }

        // The colours of WatchHead levels: quiet, good, running, bad, warning.
        public static Color Watch(Theme t, int level)
        {
            switch (level)
            {
                case WatchHead.Good: return t.OkFg;
                case WatchHead.Running: return t.Accent;
                case WatchHead.Bad: return t.ErrFg;
                case WatchHead.Warn: return t.WarnFg;
                default: return t.Text3;
            }
        }

        public static void Card(Graphics g, Rectangle bounds, Theme t, Color fill, Color line)
        {
            RectangleF r = new RectangleF(bounds.X + 0.5f, bounds.Y + 0.5f, bounds.Width - 1.5f, bounds.Height - 1.5f);
            Shapes.Fill(g, r, Dpi.S(12), fill);
            Shapes.Stroke(g, r, Dpi.S(12), line, 1f);
        }

        // A soft tint of a colour on a card, for a failed card or a chip.
        public static Color Tint(Theme t, Color basis, Color tint, float dark, float light)
        {
            return Theme.Mix(basis, tint, t.IsDark ? dark : light);
        }

        public static void Focus(Graphics g, Rectangle r, Theme t)
        {
            RectangleF rf = new RectangleF(r.X + 1f, r.Y + 1f, r.Width - 3f, r.Height - 3f);
            Shapes.Stroke(g, rf, Dpi.S(12), t.Accent, 2f);
        }
    }

    // A section heading of the new Overview: the title, a note after it and, when there is one, a link at the right.
    public sealed class V3Head : FlatControl
    {
        public string Title = "", Note = "", Link = "";
        public event EventHandler LinkClicked;
        Rectangle linkRect;

        public V3Head()
        {
            TabStop = false;
            AccessibleRole = AccessibleRole.StaticText;
        }

        public int Measure()
        {
            return OvFonts.Section.Height + Dpi.S(8);
        }

        public void Set(string title, string note, string link)
        {
            Title = title ?? "";
            Note = note ?? "";
            Link = link ?? "";
            TabStop = Link.Length > 0;
            AccessibleName = Title + (Link.Length > 0 ? ", " + Link : "");
            AccessibleRole = Link.Length > 0 ? AccessibleRole.Link : AccessibleRole.StaticText;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Bg);
            Font f = OvFonts.Section;
            int tw = Draw.Measure(Title, f).Width + 2;
            Draw.Text(g, Title, f, new Rectangle(0, 0, Math.Min(tw, Width), Height), T.Text, Draw.Line);
            linkRect = Rectangle.Empty;
            int right = Width;
            if (Link.Length > 0)
            {
                int lw = Draw.Measure(Link, Fonts.Ui).Width + Dpi.S(8);
                linkRect = new Rectangle(Width - lw, 0, lw, Height);
                Draw.Text(g, Link, Fonts.Ui, linkRect, hover ? T.AccentHover : T.Accent, Draw.Line | TextFormatFlags.Right);
                right = linkRect.X - Dpi.S(8);
                if (Focused) using (Pen p = new Pen(T.Accent)) g.DrawRectangle(p, new Rectangle(linkRect.X, linkRect.Y + 2, linkRect.Width - 1, linkRect.Height - 5));
            }
            if (Note.Length > 0)
            {
                int x = tw + Dpi.S(12);
                Draw.Text(g, Note, Fonts.Small, new Rectangle(x, 0, Math.Max(0, right - x), Height), T.Text3, Draw.Line);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool on = linkRect.Contains(e.Location);
            Cursor = on ? Cursors.Hand : Cursors.Default;
            if (on != hover) { hover = on; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            Cursor = Cursors.Default;
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button == MouseButtons.Left && linkRect.Contains(e.Location)) Raise();
        }

        protected override bool IsInputKey(Keys keyData)
        {
            return keyData == Keys.Enter || keyData == Keys.Space || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if ((e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) && Link.Length > 0) { e.Handled = true; Raise(); }
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        void Raise()
        {
            Safe.Run(delegate { if (LinkClicked != null) LinkClicked(this, EventArgs.Empty); });
        }
    }

    // The cards of Now: a ring with the percent, the device, who, the step and the time left. Failed ones are red.
    public sealed class V3NowCards : FlatControl
    {
        public readonly List<NowCardData> Items = new List<NowCardData>();
        public string EmptyText = "Nothing deploys right now.";
        public event Action<NowCardData> Clicked;
        int selected = -1;
        readonly HoverFade fade;

        public V3NowCards()
        {
            TabStop = true;
            AccessibleRole = AccessibleRole.List;
            AccessibleName = "Deploying now";
            fade = new HoverFade(this);
        }

        static int Gap { get { return Dpi.S(16); } }
        static int CardH { get { return OvFonts.Section.Height + Fonts.Small.Height * 3 + Dpi.S(36); } }

        int Cols(int width)
        {
            int n = Math.Max(1, (width + Gap) / (Dpi.S(300) + Gap));
            return Math.Min(3, n);
        }

        public int Measure(int width)
        {
            if (Items.Count == 0) return Fonts.Ui.Height + Dpi.S(16);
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

        public void SetItems(List<NowCardData> l)
        {
            Items.Clear();
            if (l != null) Items.AddRange(l);
            if (selected >= Items.Count) selected = Items.Count - 1;
            AccessibleName = "Deploying now, " + Items.Count + (Items.Count == 1 ? " device" : " devices");
            Invalidate();
        }

        Color RingColor(NowCardData c)
        {
            return c.Failed ? T.ErrFg : c.Slow ? T.WarnFg : T.Accent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Bg);
            if (Items.Count == 0)
            {
                Draw.Text(g, EmptyText, Fonts.Ui, new Rectangle(0, 0, Width, Height), T.Text3, Draw.Line);
                return;
            }
            for (int k = 0; k < Items.Count; k++)
            {
                NowCardData c = Items[k];
                Rectangle r = CardRect(k);
                float lit = fade.Of(k);
                Color fill = c.Failed ? V3Look.Tint(T, T.Card, T.ErrFg, 0.14f, 0.07f) : T.Card;
                if (lit > 0) fill = Theme.Mix(fill, T.Hover, lit);
                Color line = c.Failed ? T.ErrFg : Theme.Mix(T.Divider, T.Accent, 0.6f * lit);
                V3Look.Card(g, r, T, fill, line);
                Color rc = RingColor(c);
                int d = Dpi.S(58);
                RectangleF rr = new RectangleF(r.X + Dpi.S(16), r.Y + (r.Height - d) / 2f, d, d);
                Hero.Ring(g, rr, c.Percent / 100.0, Dpi.S(6), rc, Theme.Mix(fill, T.Text3, 0.35f));
                if (c.PercentText.Length > 0)
                    Draw.Text(g, c.PercentText, Fonts.SmallSemibold, Rectangle.Round(rr), T.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                int x = r.X + Dpi.S(16) + d + Dpi.S(14), w = r.Right - x - Dpi.S(14);
                int y = r.Y + Dpi.S(14);
                Draw.Text(g, c.Name, OvFonts.Section, new Rectangle(x, y, w, OvFonts.Section.Height), T.Text, Draw.Line);
                y += OvFonts.Section.Height + Dpi.S(2);
                Draw.Text(g, Fit.Text(c.Who, Fonts.Small, w), Fonts.Small, new Rectangle(x, y, w, Fonts.Small.Height + 2), T.Text3, Draw.Line);
                y += Fonts.Small.Height + Dpi.S(2);
                // Cut with an ellipsis that shows, not at the edge of the card.
                Draw.Text(g, Fit.Text(c.Step, Fonts.Small, w), Fonts.Small, new Rectangle(x, y, w, Fonts.Small.Height + 2), T.Text2, Draw.Line);
                y += Fonts.Small.Height + Dpi.S(2);
                Draw.Text(g, c.Left, Fonts.SmallSemibold, new Rectangle(x, y, w, Fonts.Small.Height + 2), rc, Draw.Line);
                if (Focused && k == selected) V3Look.Focus(g, r, T);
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
            if (k >= 0) { selected = k; Open(k); }
        }

        void Open(int k)
        {
            if (k < 0 || k >= Items.Count) return;
            NowCardData c = Items[k];
            Safe.Run(delegate { if (Clicked != null) Clicked(c); });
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
            int cols = Cols(Width), k = selected < 0 ? 0 : selected;
            switch (e.KeyCode)
            {
                case Keys.Left: k = Math.Max(0, k - 1); break;
                case Keys.Right: k = Math.Min(Items.Count - 1, k + 1); break;
                case Keys.Up: k = Math.Max(0, k - cols); break;
                case Keys.Down: k = Math.Min(Items.Count - 1, k + cols); break;
                case Keys.Home: k = 0; break;
                case Keys.End: k = Items.Count - 1; break;
                case Keys.Enter: e.Handled = true; Open(k); return;
                default: return;
            }
            e.Handled = true;
            selected = k;
            Invalidate();
        }

        protected override void OnGotFocus(EventArgs e)
        {
            if (selected < 0 && Items.Count > 0) selected = 0;
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        public void ClearHover()
        {
            fade.Set(null);
        }
    }

    // A card with a heading and a link, which the two cards under Now build on.
    public abstract class V3Card : FlatControl
    {
        public string Title = "", Link = "";
        public event EventHandler LinkClicked;
        protected Rectangle linkRect;

        protected static int Pad { get { return Dpi.S(18); } }

        protected int HeadH { get { return OvFonts.Section.Height + Dpi.S(12); } }

        public void SetHead(string title, string link)
        {
            Title = title ?? "";
            Link = link ?? "";
            AccessibleName = Title;
            Invalidate();
        }

        protected void PaintHead(Graphics g)
        {
            Draw.Text(g, Title, OvFonts.Section, new Rectangle(Pad, Pad, Width - Pad * 2, OvFonts.Section.Height), T.Text, Draw.Line);
            linkRect = Rectangle.Empty;
            if (Link.Length == 0) return;
            int lw = Draw.Measure(Link, Fonts.Ui).Width + Dpi.S(8);
            linkRect = new Rectangle(Width - Pad - lw, Pad, lw, OvFonts.Section.Height);
            Draw.Text(g, Link, Fonts.Ui, linkRect, hover && linkHot ? T.AccentHover : T.Accent, Draw.Line | TextFormatFlags.Right);
        }

        protected bool linkHot;

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool on = linkRect.Contains(e.Location);
            if (on != linkHot) { linkHot = on; Invalidate(); }
            Cursor = on || OverRow(e.Location) ? Cursors.Hand : Cursors.Default;
            base.OnMouseMove(e);
        }

        protected virtual bool OverRow(Point p) { return false; }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button == MouseButtons.Left && linkRect.Contains(e.Location) && LinkClicked != null) Safe.Run(delegate { LinkClicked(this, EventArgs.Empty); });
        }
    }

    // Needs attention: one soft row per thing, with a dot in the colour of its level.
    public sealed class V3AttentionCard : V3Card
    {
        public readonly List<AttentionTile> Rows = new List<AttentionTile>();
        public string EmptyText = "Nothing needs you.";
        public event Action<AttentionTile> RowClicked;
        int selected = -1;
        readonly List<Rectangle> hits = new List<Rectangle>();

        public V3AttentionCard()
        {
            TabStop = true;
            AccessibleRole = AccessibleRole.List;
            AccessibleName = "Needs attention";
        }

        int RowH(AttentionTile t, int w)
        {
            int tw = Math.Max(Dpi.S(60), w - Dpi.S(12) * 2 - Dpi.S(22));
            return Dpi.S(12) * 2 + Fonts.UiSemibold.Height + (string.IsNullOrEmpty(t.Text) ? 0 : Dpi.S(2) + Draw.WrapHeight(t.Text, Fonts.Small, tw));
        }

        public int Measure(int width)
        {
            int h = Pad + HeadH;
            int inner = width - Pad * 2;
            if (Rows.Count == 0) return h + Fonts.Ui.Height + Pad;
            foreach (AttentionTile t in Rows) h += RowH(t, inner) + Dpi.S(8);
            return h - Dpi.S(8) + Pad;
        }

        public void SetRows(IEnumerable<AttentionTile> l)
        {
            Rows.Clear();
            if (l != null) Rows.AddRange(l);
            if (selected >= Rows.Count) selected = Rows.Count - 1;
            AccessibleName = "Needs attention, " + Rows.Count + (Rows.Count == 1 ? " item" : " items");
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Bg);
            V3Look.Card(g, new Rectangle(0, 0, Width, Height), T, T.Card, T.Divider);
            PaintHead(g);
            hits.Clear();
            int y = Pad + HeadH, x = Pad, inner = Width - Pad * 2;
            if (Rows.Count == 0)
            {
                Draw.Text(g, EmptyText, Fonts.Ui, new Rectangle(x, y, inner, Fonts.Ui.Height + 2), T.Text3, Draw.Line);
                return;
            }
            for (int k = 0; k < Rows.Count; k++)
            {
                AttentionTile t = Rows[k];
                int h = RowH(t, inner);
                Rectangle r = new Rectangle(x, y, inner, h);
                hits.Add(r);
                Color fill = T.CardAlt;
                if (k == hoverRow) fill = Theme.Mix(fill, T.Hover, 0.6f);
                RectangleF rf = new RectangleF(r.X, r.Y, r.Width, r.Height);
                Shapes.Fill(g, rf, Dpi.S(10), fill);
                Color dot = V3Look.Level(T, t.Level >= 2 ? 3 : t.Level == 1 ? 2 : 0);
                int ds = Dpi.S(10);
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (SolidBrush b = new SolidBrush(dot)) g.FillEllipse(b, r.X + Dpi.S(12), r.Y + Dpi.S(12) + (Fonts.UiSemibold.Height - ds) / 2, ds, ds);
                int tx = r.X + Dpi.S(12) + ds + Dpi.S(12), tw = r.Right - tx - Dpi.S(12);
                Draw.Text(g, t.Title, Fonts.UiSemibold, new Rectangle(tx, r.Y + Dpi.S(12), tw, Fonts.UiSemibold.Height), T.Text, Draw.Line);
                if (!string.IsNullOrEmpty(t.Text))
                    Draw.Text(g, t.Text, Fonts.Small, new Rectangle(tx, r.Y + Dpi.S(12) + Fonts.UiSemibold.Height + Dpi.S(2), tw, r.Height - Dpi.S(12) - Fonts.UiSemibold.Height - Dpi.S(2)), T.Text2, Draw.Wrap);
                if (Focused && k == selected)
                {
                    using (Pen p = new Pen(T.Accent, 2f)) g.DrawRectangle(p, r.X + 1, r.Y + 1, r.Width - 3, r.Height - 3);
                }
                y += h + Dpi.S(8);
            }
        }

        int hoverRow = -1;

        int At(Point p)
        {
            for (int k = 0; k < hits.Count; k++) if (hits[k].Contains(p)) return k;
            return -1;
        }

        protected override bool OverRow(Point p) { return At(p) >= 0; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int k = At(e.Location);
            if (k != hoverRow) { hoverRow = k; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (hoverRow != -1) { hoverRow = -1; Invalidate(); }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            int k = e.Button == MouseButtons.Left ? At(e.Location) : -1;
            if (k >= 0) { selected = k; Open(k); }
        }

        void Open(int k)
        {
            if (k < 0 || k >= Rows.Count) return;
            AttentionTile t = Rows[k];
            Safe.Run(delegate { if (RowClicked != null) RowClicked(t); });
        }

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Up: case Keys.Down: case Keys.Home: case Keys.End: case Keys.Enter: return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (Rows.Count == 0) return;
            int k = selected < 0 ? 0 : selected;
            switch (e.KeyCode)
            {
                case Keys.Up: k = Math.Max(0, k - 1); break;
                case Keys.Down: k = Math.Min(Rows.Count - 1, k + 1); break;
                case Keys.Home: k = 0; break;
                case Keys.End: k = Rows.Count - 1; break;
                case Keys.Enter: e.Handled = true; Open(k); return;
                default: return;
            }
            e.Handled = true;
            selected = k;
            Invalidate();
        }

        protected override void OnGotFocus(EventArgs e)
        {
            if (selected < 0 && Rows.Count > 0) selected = 0;
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    }

    // By customer: a bar of done and failed per customer, and a key.
    public sealed class V3CustomerCard : V3Card
    {
        public readonly List<CustomerBar> Bars = new List<CustomerBar>();
        public string EmptyText = "Nothing finished in this range.";
        public int More;

        public V3CustomerCard()
        {
            TabStop = false;
            AccessibleRole = AccessibleRole.Table;
            AccessibleName = "By customer";
        }

        int BarH { get { return Fonts.Ui.Height + Dpi.S(6) + Dpi.S(10); } }

        public int Measure(int width)
        {
            int h = Pad + HeadH;
            if (Bars.Count == 0) return h + Fonts.Ui.Height + Pad;
            h += Bars.Count * (BarH + Dpi.S(14)) + Fonts.Small.Height;
            if (More > 0) h += Fonts.Small.Height + Dpi.S(6);
            return h + Pad;
        }

        public void SetBars(IEnumerable<CustomerBar> l, int more)
        {
            Bars.Clear();
            if (l != null) Bars.AddRange(l);
            More = more;
            List<string> names = new List<string>();
            foreach (CustomerBar b in Bars) names.Add(b.Name + ": " + b.Text);
            AccessibleName = "By customer. " + string.Join("; ", names.ToArray());
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Bg);
            V3Look.Card(g, new Rectangle(0, 0, Width, Height), T, T.Card, T.Divider);
            PaintHead(g);
            int y = Pad + HeadH, x = Pad, inner = Width - Pad * 2;
            if (Bars.Count == 0)
            {
                Draw.Text(g, EmptyText, Fonts.Ui, new Rectangle(x, y, inner, Fonts.Ui.Height + 2), T.Text3, Draw.Line);
                return;
            }
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            foreach (CustomerBar b in Bars)
            {
                int nw = Draw.Measure(b.Name, Fonts.UiSemibold).Width + 2;
                Draw.Text(g, b.Name, Fonts.UiSemibold, new Rectangle(x, y, Math.Min(nw, inner), Fonts.Ui.Height), T.Text, Draw.Line);
                int tx = x + nw + Dpi.S(12);
                Draw.Text(g, b.Text, Fonts.Small, new Rectangle(tx, y, Math.Max(0, x + inner - tx), Fonts.Ui.Height), T.Text3, Draw.Line | TextFormatFlags.Right);
                y += Fonts.Ui.Height + Dpi.S(6);
                int bh = Dpi.S(10);
                RectangleF track = new RectangleF(x, y, inner, bh);
                Shapes.Fill(g, track, bh / 2f, T.CardAlt);
                int total = b.OkPercent + b.BadPercent;
                if (total > 0)
                {
                    float okw = inner * b.OkPercent / 100f;
                    // The two parts are drawn inside the track's rounded ends.
                    Region old = g.Clip;
                    using (System.Drawing.Drawing2D.GraphicsPath p = Shapes.Round(track, bh / 2f)) g.SetClip(p, System.Drawing.Drawing2D.CombineMode.Intersect);
                    if (okw > 0) using (SolidBrush ok = new SolidBrush(T.OkFg)) g.FillRectangle(ok, x, y, okw, bh);
                    if (b.BadPercent > 0) using (SolidBrush bad = new SolidBrush(T.ErrFg)) g.FillRectangle(bad, x + okw, y, inner - okw, bh);
                    g.Clip = old;
                }
                y += bh + Dpi.S(14);
            }
            if (More > 0)
            {
                Draw.Text(g, "and " + More + " more in Reports", Fonts.Small, new Rectangle(x, y, inner, Fonts.Small.Height + 2), T.Text3, Draw.Line);
                y += Fonts.Small.Height + Dpi.S(6);
            }
            int kx = x;
            kx = Key(g, kx, y, T.OkFg, "Done");
            Key(g, kx + Dpi.S(18), y, T.ErrFg, "Failed");
        }

        int Key(Graphics g, int x, int y, Color c, string text)
        {
            int s = Dpi.S(10);
            RectangleF r = new RectangleF(x, y + (Fonts.Small.Height - s) / 2f, s, s);
            Shapes.Fill(g, r, Dpi.S(3), c);
            int tw = Draw.Measure(text, Fonts.Small).Width + 2;
            Draw.Text(g, text, Fonts.Small, new Rectangle(x + s + Dpi.S(6), y, tw, Fonts.Small.Height + 2), T.Text3, Draw.Line);
            return x + s + Dpi.S(6) + tw;
        }
    }

    // A line of small print, such as the one that says numbers are not complete.
    public sealed class V3Note : FlatControl
    {
        public string Text2 = "";
        public int Level;

        public V3Note()
        {
            TabStop = false;
            AccessibleRole = AccessibleRole.StaticText;
        }

        public void Set(string text, int level)
        {
            Text2 = text ?? "";
            Level = level;
            AccessibleName = Text2;
            Visible = Text2.Length > 0;
            Invalidate();
        }

        public int Measure(int width)
        {
            if (Text2.Length == 0) return 0;
            return Math.Max(Fonts.Small.Height, Draw.WrapHeight(Text2, Fonts.Small, width - Dpi.S(28))) + Dpi.S(16);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Bg);
            if (Text2.Length == 0) return;
            V3Look.Card(g, new Rectangle(0, 0, Width, Height), T, V3Look.Tint(T, T.Card, T.WarnFg, 0.10f, 0.06f), Theme.Mix(T.Divider, T.WarnFg, 0.5f));
            Draw.Text(g, Text2, Fonts.Small, new Rectangle(Dpi.S(14), Dpi.S(8), Width - Dpi.S(28), Height - Dpi.S(16)), T.Text2, Draw.Wrap);
        }
    }

    // Overview in the new layout: the cards that follow the shared time range, Now and Needs attention (both current),
    // and By customer. It reads nothing itself: the snapshot and the report come from the shell.
    public sealed class V3OverviewPage : ShellPage
    {
        public const int NowCardsMax = 6;

        public event Action<OverviewDevice> OpenDevice;
        public event Action<AttentionTile> AttentionClicked;
        public event Action<string> SetupClicked;
        // "Back to classic", at the right of the headline.
        public event EventHandler BackToClassic;
        // What the window adds to Needs attention (a newer version to publish, and so on), and what is not set up yet.
        public Func<List<AttentionTile>> ExtraTiles;
        public Func<string, List<SetupNeed>> Needs;
        // The state of the Overview read, for the offline line. Set when the loader has one.
        public ReadStatus ConnectionStatus;

        readonly Panel col = new Panel();
        readonly OverviewHeadline headline = new OverviewHeadline();
        readonly FlatButton bClassic = new FlatButton("Back to classic", null);
        bool classicAllowed;
        readonly V3Note partial = new V3Note();
        readonly KpiStrip kpi = new KpiStrip();
        readonly V3Head nowHead = new V3Head();
        readonly V3NowCards nowCards = new V3NowCards();
        readonly V3AttentionCard attention = new V3AttentionCard();
        readonly V3CustomerCard customers = new V3CustomerCard();
        readonly OverviewTile setup = new OverviewTile("Setup");

        OverviewData data;
        Vice.Shared.VersionChip versionChip;
        Vice.Shared.VersionBar versionBar;
        RangeReport report;
        bool active, shotMode;
        int request;
        OverviewSnapshot shotSnap;
        List<SetupNeed> needs = new List<SetupNeed>();
        string statusText = "";
        bool shotEmpty;
        TimeRange shownRange;

        public V3OverviewPage()
        {
            AccessibleName = "Overview";
            AutoScroll = true;
            ThemedScroll.Attach(this, delegate { return Theme ?? TrackVice.Theme.Light(); });
            kpi.Visible = false;
            partial.Visible = false;
            attention.SetHead("Needs attention", "");
            customers.SetHead("By customer", "Open in Reports \u203a");
            setup.Mode = TileMode.List;
            setup.Visible = false;
            bClassic.Compact = true;
            bClassic.Outline = true;
            bClassic.AutoWidth();
            bClassic.Visible = false;
            bClassic.Click += Safe.Wrap(delegate { if (BackToClassic != null) BackToClassic(this, EventArgs.Empty); });
            col.Controls.Add(headline);
            col.Controls.Add(bClassic);
            col.Controls.Add(partial);
            col.Controls.Add(kpi);
            col.Controls.Add(nowHead);
            col.Controls.Add(nowCards);
            col.Controls.Add(attention);
            col.Controls.Add(customers);
            col.Controls.Add(setup);
            Controls.Add(col);
            Resize += delegate { Relayout(); };

            kpi.Clicked += delegate (int k) { Safe.Run(delegate { KpiClicked(k); }); };
            nowHead.LinkClicked += delegate { Go(ShellPages.Devices, "chip=deploying"); };
            nowCards.Clicked += delegate (NowCardData c) { if (OpenDevice != null && c.Dev != null) OpenDevice(c.Dev); };
            attention.RowClicked += delegate (AttentionTile t) { if (AttentionClicked != null) AttentionClicked(t); };
            customers.LinkClicked += delegate { Go(ShellPages.Reports, "tab=customers"); };
            setup.RowClicked += delegate (TileRow r)
            {
                Safe.Run(delegate
                {
                    SetupNeed n = r.Tag as SetupNeed;
                    if (n == null) return;
                    if (SetupClicked != null) SetupClicked(n.Id);
                    if (Ctx != null) Ctx.ReadSnapshot(true);
                });
            };
        }


        // The version chip after the headline and the bar for a newer release under it. Set once by the window.
        public void SetVersion(Vice.Shared.VersionChip chip, Vice.Shared.VersionBar bar)
        {
            if (versionChip != null || chip == null || bar == null) return;
            versionChip = chip;
            versionBar = bar;
            chip.Relayout += delegate { Relayout(); };
            bar.Relayout += delegate { Relayout(); };
            col.Controls.Add(chip);
            col.Controls.Add(bar);
            Relayout();
        }

        // False when a policy fixes the layout: there is no way back then.
        public bool ClassicAllowed
        {
            set
            {
                if (classicAllowed == value) return;
                classicAllowed = value;
                Relayout();
            }
        }

        public override string Id { get { return ShellPages.Overview; } }
        public override string Title { get { return "Overview"; } }
        public override bool UsesTimeRange { get { return true; } }
        public override bool UsesCustomerFilter { get { return true; } }
        public override bool UsesSnapshot { get { return true; } }
        public override ReadStatus Connection { get { return ConnectionStatus; } }

        void Go(string page, string state)
        {
            Safe.Run(delegate { if (Ctx != null) Ctx.Go(page, state); });
        }

        // ---------- lifecycle ----------

        public override void Activate(ShellContext ctx, string state)
        {
            base.Activate(ctx, state);
            active = true;
            shotMode = false;
            Render();
        }

        public override void Deactivate()
        {
            active = false;
            request++;
            nowCards.ClearHover();
            kpi.ClearHover();
        }

        public override void RangeChanged(TimeRange r) { if (active) Render(); }
        public override void CustomerChanged(string customer) { if (active) Render(); }
        public override void SnapshotChanged() { if (active) Render(); }

        public override void RefreshNow(bool force)
        {
            if (Ctx != null && !shotMode) Ctx.ReadSnapshot(force);
        }

        public override bool FocusSearch() { return false; }

        // ---------- data ----------

        OverviewSnapshot Snap
        {
            get
            {
                if (shotMode) return shotSnap;
                return Ctx != null && Ctx.Snapshot != null ? Ctx.Snapshot() : null;
            }
        }

        TimeRange Range
        {
            get { return Ctx != null && Ctx.View != null ? Ctx.View.Range : TimeRange.Default; }
        }

        string Customer
        {
            get { return Ctx != null && Ctx.View != null ? Ctx.View.Customer : null; }
        }

        OverviewFilter Filter
        {
            get { return Ctx != null && Ctx.View != null ? Ctx.View.Filter(DeviceSides.Both) : new OverviewFilter(); }
        }

        // Draws what is known now, and asks the shell for the report of the range; the page is drawn again when it comes.
        void Render()
        {
            if (Ctx == null) return;
            DateTime now = DateTime.UtcNow;
            OverviewSnapshot snap = Snap;
            bool fresh = snap != null;
            if (snap == null) snap = new OverviewSnapshot();
            OverviewFilter f = Filter;
            List<AttentionTile> extra = ExtraTiles != null ? ExtraTiles() : null;
            data = OverviewModel.Build(snap, f, now, DateTime.Today.ToUniversalTime(), extra);
            // The picture of an empty PC shows what a new PC shows: the setup tile with nothing set up.
            needs = shotMode ? (shotEmpty ? OverviewModel.SetupNeeds(new SideFacts(), f.Side) : new List<SetupNeed>()) : Needs != null ? Needs(f.Side) : new List<SetupNeed>();
            TimeRange r = Range;
            if (shownRange != r) { report = null; shownRange = r; }
            Apply(fresh);
            if (shotMode) return;
            int req = ++request;
            Ctx.Report(f, delegate (RangeReport rep)
            {
                if (!active || req != request) return;
                report = rep;
                Apply(true);
            });
        }

        // Fills the controls from data and report.
        void Apply(bool haveSnap)
        {
            if (data == null) return;
            TimeRange r = Range;
            bool has = data.HasSources;
            int level;
            int attn = OverviewRange.AttentionCount(data, out level);
            headline.HasSources = has;
            headline.Deploying = data.Now.Count;
            headline.Attention = attn;
            headline.AttentionLevel = level;
            string head = OverviewRange.Head(DateTime.Now, Customer, DeviceSides.Both, r, CultureInfo.CurrentCulture);
            headline.Sub = statusText.Length == 0 ? head : head + " \u00b7 " + statusText.TrimEnd('.');
            headline.Invalidate();

            kpi.Visible = has;
            kpi.Cells.Clear();
            List<RangeKpi> ks = OverviewRange.Kpis(data, report, r);
            for (int k = 0; k < ks.Count; k++)
            {
                KpiCell c = new KpiCell();
                c.Label = ks[k].Label;
                c.Value = ks[k].Value;
                c.Delta = ks[k].Delta;
                c.Level = ks[k].Level;
                c.Link = ks[k].Link;
                c.Ring = ks[k].Ring;
                if (report == null && k > 0) { c.Value = "-"; c.Delta = "Reading\u2026"; c.Level = 0; c.Link = false; c.Ring = null; }
                kpi.Cells.Add(c);
            }
            kpi.Invalidate();
            partial.Set(((report != null ? OverviewRange.PartialLine(report) : "") + (data != null && data.NewestOnly != null ? " " + data.NewestOnly : "")).Trim(), 2);

            int nowN = data.Now.Count;
            nowHead.Visible = has;
            nowHead.Set("Now", nowN > 0 ? nowN + " deploying" : "", nowN > NowCardsMax ? "View all " + nowN + " \u203a" : (nowN > 0 ? "View all " + nowN + " \u203a" : ""));
            nowCards.Visible = has;
            nowCards.SetItems(OverviewRange.Cards(data, NowCardsMax));

            attention.SetRows(data.Attention);
            attention.Visible = has;
            attention.SetHead("Needs attention", "");
            int more = 0;
            customers.SetBars(OverviewRange.ByCustomer(report, 6, out more), more);
            customers.EmptyText = report == null ? "Reading\u2026" : "Nothing finished in " + r.Label + ".";
            customers.SetHead("By customer", "Open in Reports \u203a");
            customers.Visible = has;

            setup.Rows.Clear();
            foreach (SetupNeed n in needs)
            {
                TileRow row = new TileRow();
                row.Text = n.Title;
                row.Sub = n.Text;
                row.Link = n.ActionText;
                row.Wrap = true;
                row.Tag = n;
                setup.Rows.Add(row);
            }
            int missing = OverviewModel.Missing(needs);
            setup.Note = missing > 0 ? missing + " missing" : null;
            setup.Visible = needs.Count > 0;
            Relayout();
            setup.Invalidate();
        }

        void KpiClicked(int k)
        {
            if (data == null) return;
            if (k == 0) Go(ShellPages.Devices, "chip=deploying");
            else if (k == 1) Go(ShellPages.Reports, "tab=overview");
            else if (k == 2) Go(ShellPages.Devices, "chip=failed");
        }

        public string StatusText
        {
            set
            {
                string v = (value ?? "").Trim();
                if (statusText == v) return;
                statusText = v;
                if (data != null) Apply(true);
            }
        }

        // ---------- layout ----------

        bool laying;

        void Relayout()
        {
            if (laying) return;
            laying = true;
            try { Lay(); }
            finally { laying = false; }
        }

        void Lay()
        {
            int pad = Dpi.S(24);
            int avail = Width - SystemInformation.VerticalScrollBarWidth;
            int w = Math.Min(Dpi.S(1280), Math.Max(Dpi.S(320), avail - pad * 2));
            int gap = Dpi.S(16), section = Dpi.S(24);
            bool two = w >= Dpi.S(860);
            int half = two ? (w - gap) / 2 : w;
            int y = 0;
            col.SuspendLayout();
            if (versionChip != null) headline.Reserve = versionChip.Measure().Width + Dpi.S(12);
            // The button takes room beside the headline only; a window too narrow for both leaves it out (Ctrl+K has it).
            int tw = classicAllowed ? bClassic.Width + Dpi.S(16) : 0;
            bool classic = tw > 0 && headline.TitleRight + headline.Reserve + tw <= w;
            if (!classic) tw = 0;
            bClassic.Visible = classic;
            headline.ReserveRight = tw;
            int hh = headline.Measure(w);
            headline.SetBounds(0, y, w, hh);
            headline.Invalidate();
            if (classic) bClassic.SetBounds(w - bClassic.Width, y + Math.Max(0, (OvFonts.Headline.Height + Dpi.S(2) - bClassic.Height) / 2), bClassic.Width, bClassic.Height);
            if (classic) bClassic.BringToFront();
            if (versionChip != null)
            {
                Size cs = versionChip.Measure();
                headline.Reserve = cs.Width + Dpi.S(12);
                int cx = Math.Min(headline.TitleRight + Dpi.S(12), w - tw - cs.Width);
                versionChip.SetBounds(Math.Max(0, cx), y + Math.Max(0, (OvFonts.Headline.Height - cs.Height) / 2), cs.Width, cs.Height);
                versionChip.BringToFront();
            }
            y += hh + Dpi.S(16);
            if (versionBar != null && versionBar.Wanted)
            {
                int vh = versionBar.Measure(w);
                versionBar.SetBounds(0, y, w, vh);
                y += vh + Dpi.S(16);
            }
            if (partial.Visible)
            {
                int ph = partial.Measure(w);
                partial.SetBounds(0, y, w, ph);
                y += ph + Dpi.S(12);
            }
            if (kpi.Visible)
            {
                int kh = kpi.Measure(w);
                kpi.SetBounds(0, y, w, kh);
                y += kh + section;
            }
            if (setup.Visible)
            {
                int sh = setup.Measure(w);
                setup.SetBounds(0, y, w, sh);
                y += sh + section;
            }
            if (nowHead.Visible)
            {
                int nh = nowHead.Measure();
                nowHead.SetBounds(0, y, w, nh);
                y += nh + Dpi.S(4);
                int ch = nowCards.Measure(w);
                nowCards.SetBounds(0, y, w, ch);
                y += ch + section;
            }
            if (attention.Visible)
            {
                int ah = attention.Measure(half), bh = customers.Measure(half);
                if (two)
                {
                    int h = Math.Max(ah, bh);
                    attention.SetBounds(0, y, half, h);
                    customers.SetBounds(half + gap, y, w - half - gap, h);
                    y += h;
                }
                else
                {
                    attention.SetBounds(0, y, w, ah);
                    y += ah + gap;
                    customers.SetBounds(0, y, w, bh);
                    y += bh;
                }
            }
            col.ResumeLayout(true);
            col.SetBounds(Math.Max(pad, (avail - w) / 2), Dpi.S(24) + AutoScrollPosition.Y, w, y + Dpi.S(32));
            setup.PerformLayout();
        }

        // ---------- look ----------

        public override void ApplyTheme(Theme t)
        {
            base.ApplyTheme(t);
            col.BackColor = t.Bg;
            headline.ApplyTheme(t);
            bClassic.ApplyTheme(t);
            partial.ApplyTheme(t);
            kpi.ApplyTheme(t);
            nowHead.ApplyTheme(t);
            nowCards.ApplyTheme(t);
            attention.ApplyTheme(t);
            customers.ApplyTheme(t);
            setup.ApplyTheme(t);
            if (versionChip != null) { versionChip.Invalidate(); versionBar.Invalidate(); }
            Invalidate(true);
        }

        // ---------- pictures ----------

        // Made-up data, no network: the demo devices of Contoso, Fabrikam and Northwind, and the range of the view.
        public override void Shot(ShotRequest r)
        {
            DateTime now = DateTime.UtcNow;
            shotMode = true;
            active = true;
            if (Ctx == null) return;
            // --select empty: nothing seen yet, as on a PC that was just installed.
            bool empty = r != null && r.Select == "empty";
            shotEmpty = empty;
            List<IOverviewSource> sources = empty ? new List<IOverviewSource>() : OverviewDemo.Sources(now);
            shotSnap = new OverviewLoader(empty ? null : sources).Read(now, true);
            if (r != null && r.Select == OverviewDemo.NotReachedSelect) OverviewDemo.MarkNotReached(shotSnap, now);
            OverviewFilter f = Filter;
            TimeRange range = Range;
            report = RangeReport.Build(shotSnap, sources, f, range, now, false);
            if (!range.InSnapshot && !report.Partial)
            {
                report.Partial = true;
                report.PartialText = "Older than 7 days: counted from history records, which agents 2.9.2 and newer write. 1 customer has older agents.";
            }
            if (report.Before == null)
            {
                RangeReport before = RangeReport.Build(shotSnap, sources, f, range, range.FromUtc(now), false);
                if (before.Now.Devices > 0) report.Before = before.Now;
            }
            shownRange = range;
            statusText = empty ? "" : "Demo data, made-up devices.";
            Render();
        }
    }

    public sealed partial class MainForm
    {
        IShellPage MakeOverviewPage()
        {
            V3OverviewPage p = new V3OverviewPage();
            p.OpenDevice += delegate (OverviewDevice o) { Safe.Run(delegate { OpenOverviewDevice(o); }); };
            p.AttentionClicked += delegate (AttentionTile t) { Safe.Run(delegate { OpenAttention(t); }); };
            p.SetupClicked += delegate (string id) { Safe.Run(delegate { OverviewSetup(id); }); };
            p.BackToClassic += delegate { SetLayoutLater(false, true); };
            p.ClassicAllowed = LayoutChoice.CanSwitch(layoutPolicy);
            p.ExtraTiles = delegate { return extraTiles; };
            p.SetVersion(NewVersionChip(), NewVersionBar());
            p.Needs = delegate (string side)
            {
                SideFacts f = Facts();
                return OverviewModel.SetupNeeds(f, side);
            };
            return p;
        }
    }
}
