namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Windows.Forms;

    // A small button with a chevron, to fold a panel to the side or the top of the Mobile page and back.
    public sealed class MobileFoldButton : FlatControl
    {
        // 0 left, 1 right, 2 up, 3 down: where the chevron points.
        int dir = 1;

        public MobileFoldButton(string name)
        {
            TabStop = true;
            Cursor = Cursors.Hand;
            Size = new Size(Dpi.S(30), Dpi.S(30));
            AccessibleName = name;
            AccessibleRole = AccessibleRole.PushButton;
        }

        public int Direction
        {
            get { return dir; }
            set { if (value == dir) return; dir = value; Invalidate(); }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { OnClick(EventArgs.Empty); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Card);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            RectangleF r = new RectangleF(1, 1, Width - 3, Height - 3);
            if (hover || down) Shapes.Fill(g, r, Dpi.S(8), down ? T.Pressed : T.Hover);
            float cx = Width / 2f, cy = Height / 2f, s = Dpi.S(4);
            PointF[] pts;
            if (dir == 0) pts = new PointF[] { new PointF(cx + s / 2, cy - s), new PointF(cx - s / 2, cy), new PointF(cx + s / 2, cy + s) };
            else if (dir == 1) pts = new PointF[] { new PointF(cx - s / 2, cy - s), new PointF(cx + s / 2, cy), new PointF(cx - s / 2, cy + s) };
            else if (dir == 2) pts = new PointF[] { new PointF(cx - s, cy + s / 2), new PointF(cx, cy - s / 2), new PointF(cx + s, cy + s / 2) };
            else pts = new PointF[] { new PointF(cx - s, cy - s / 2), new PointF(cx, cy + s / 2), new PointF(cx + s, cy - s / 2) };
            using (Pen p = new Pen(T.Text2, 1.8f))
            {
                p.StartCap = p.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                p.LineJoin = System.Drawing.Drawing2D.LineJoin.Round;
                g.DrawLines(p, pts);
            }
            if (Focused && ShowFocusCues) Shapes.Stroke(g, r, Dpi.S(8), T.Accent, 2f);
        }
    }

    // What the details of one phone paint: the sub line, the facts, then the sections (failed first), then what was not read.
    // It paints a MobileDetailView and is as high as that needs; the panel around it scrolls.
    sealed class MobileDetailCanvas : FlatControl
    {
        readonly List<KeyValuePair<Rectangle, string>> hits = new List<KeyValuePair<Rectangle, string>>();
        MobileDetailView view;
        public readonly Dictionary<string, bool> Over = new Dictionary<string, bool>();
        public event Action<string> SectionToggled;
        const int Pad = 16;

        public MobileDetailCanvas()
        {
            TabStop = false;
            AccessibleRole = AccessibleRole.Grouping;
            AccessibleName = "Phone details";
        }

        public MobileDetailView View
        {
            get { return view; }
            set { view = value; }
        }

        public bool IsOpen(MobileSection s)
        {
            bool v;
            return Over.TryGetValue(s.Key, out v) ? v : s.Open;
        }

        public int Measure(int width)
        {
            return Run(null, Math.Max(Dpi.S(180), width));
        }

        Color Tone(MobileItemTone t)
        {
            return t == MobileItemTone.Bad ? T.ErrFg : t == MobileItemTone.Wait ? T.WarnFg : t == MobileItemTone.Ok ? T.OkFg : T.Text3;
        }

        MobileItemTone Worst(MobileSection s)
        {
            MobileItemTone w = MobileItemTone.Quiet;
            foreach (MobileItem i in s.Items)
            {
                if (i.Tone == MobileItemTone.Bad) return MobileItemTone.Bad;
                if (i.Tone == MobileItemTone.Wait) w = MobileItemTone.Wait;
                else if (i.Tone == MobileItemTone.Ok && w == MobileItemTone.Quiet) w = MobileItemTone.Ok;
            }
            return w;
        }

        const TextFormatFlags Mid = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

        // Lays out (g null) or paints; returns the height.
        int Run(Graphics g, int w)
        {
            if (g != null) hits.Clear();
            if (view == null) return Dpi.S(40);
            int pad = Dpi.S(Pad), y = Dpi.S(4), inner = w - pad * 2;
            if (!string.IsNullOrEmpty(view.Sub))
            {
                int h = Draw.WrapHeight(view.Sub, Fonts.Ui, inner) + 2;
                if (g != null) Draw.Text(g, view.Sub, Fonts.Ui, new Rectangle(pad, y, inner, h), T.Text2, Draw.Wrap);
                y += h + Dpi.S(10);
            }
            int lw = Dpi.S(84);
            foreach (KeyValuePair<string, string> f in view.Facts)
            {
                int vw = Math.Max(Dpi.S(40), inner - lw - Dpi.S(8));
                int h = Math.Max(Fonts.Ui.Height, Draw.WrapHeight(f.Value, Fonts.Ui, vw)) + 2;
                if (g != null)
                {
                    Draw.Text(g, f.Key, Fonts.Small, new Rectangle(pad, y + Dpi.S(1), lw, Fonts.Small.Height + 2), T.Text3, Draw.Line);
                    Draw.Text(g, f.Value, Fonts.Ui, new Rectangle(pad + lw + Dpi.S(8), y, vw, h), T.Text, Draw.Wrap);
                }
                y += h + Dpi.S(4);
            }
            y += Dpi.S(6);
            if (view.Loading)
            {
                int h = Draw.WrapHeight(view.Note, Fonts.Ui, inner) + 2;
                if (g != null)
                {
                    using (Pen p = new Pen(T.Divider)) g.DrawLine(p, pad, y, w - pad, y);
                    Draw.Text(g, view.Note, Fonts.Ui, new Rectangle(pad, y + Dpi.S(10), inner, h), T.Text3, Draw.Wrap);
                }
                return y + h + Dpi.S(24);
            }
            foreach (MobileSection s in view.Sections)
            {
                if (g != null) using (Pen p = new Pen(T.Divider)) g.DrawLine(p, pad, y, w - pad, y);
                int hh = Dpi.S(36);
                bool open = IsOpen(s);
                if (g != null)
                {
                    hits.Add(new KeyValuePair<Rectangle, string>(new Rectangle(0, y, w, hh), s.Key));
                    PaintChevron(g, pad + Dpi.S(2), y + hh / 2, open);
                    int sumW = Draw.Measure(s.Summary, Fonts.Small).Width + 2;
                    int tw = Draw.Measure(s.Title, Fonts.UiSemibold).Width + 2;
                    int room = inner - Dpi.S(22);
                    bool both = tw + Dpi.S(12) + sumW <= room;
                    Draw.Text(g, Fit.Text(s.Title, Fonts.UiSemibold, both ? tw : room), Fonts.UiSemibold, new Rectangle(pad + Dpi.S(22), y, both ? tw : room, hh), T.Text, Draw.Line);
                    if (both)
                    {
                        MobileItemTone worst = Worst(s);
                        Color sc = worst == MobileItemTone.Quiet ? T.Text3 : worst == MobileItemTone.Ok ? T.Text2 : Tone(worst);
                        Draw.Text(g, s.Summary, Fonts.Small, new Rectangle(w - pad - sumW, y, sumW, hh), sc, Draw.Line | TextFormatFlags.Right);
                    }
                }
                y += hh;
                if (!open) continue;
                if (s.Items.Count == 0)
                {
                    int eh = Draw.WrapHeight(s.Empty, Fonts.Small, inner - Dpi.S(22)) + 2;
                    if (g != null) Draw.Text(g, s.Empty, Fonts.Small, new Rectangle(pad + Dpi.S(22), y, inner - Dpi.S(22), eh), T.Text3, Draw.Wrap);
                    y += eh + Dpi.S(10);
                    continue;
                }
                foreach (MobileItem it in s.Items) y = Item(g, it, y, w, pad);
                y += Dpi.S(6);
            }
            foreach (string p in view.Problems)
            {
                int h = Draw.WrapHeight(p, Fonts.Small, inner - Dpi.S(22)) + 2;
                if (g != null)
                {
                    if (p == view.Problems[0]) using (Pen pen = new Pen(T.Divider)) g.DrawLine(pen, pad, y, w - pad, y);
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    using (SolidBrush b = new SolidBrush(T.WarnFg)) g.FillEllipse(b, pad + Dpi.S(4), y + Dpi.S(12) + (Fonts.Small.Height - Dpi.S(8)) / 2, Dpi.S(8), Dpi.S(8));
                    Draw.Text(g, p, Fonts.Small, new Rectangle(pad + Dpi.S(22), y + Dpi.S(12), inner - Dpi.S(22), h), T.Text2, Draw.Wrap);
                }
                y += h + Dpi.S(12);
            }
            // The plain account of each read that failed: endpoint, status, Graph's words. Quiet, under the lists.
            foreach (string dl in view.Diagnostics)
            {
                int h = Draw.WrapHeight(dl, Fonts.Small, inner - Dpi.S(22)) + 2;
                if (g != null)
                {
                    if (dl == view.Diagnostics[0]) using (Pen pen = new Pen(T.Divider)) g.DrawLine(pen, pad, y, w - pad, y);
                    Draw.Text(g, dl, Fonts.Small, new Rectangle(pad + Dpi.S(22), y + Dpi.S(10), inner - Dpi.S(22), h), T.Text3, Draw.Wrap);
                }
                y += h + Dpi.S(10);
            }
            if (!string.IsNullOrEmpty(view.Note))
            {
                int h = Draw.WrapHeight(view.Note, Fonts.Small, inner) + 2;
                if (g != null) Draw.Text(g, view.Note, Fonts.Small, new Rectangle(pad, y + Dpi.S(8), inner, h), T.WarnFg, Draw.Wrap);
                y += h + Dpi.S(14);
            }
            return y + Dpi.S(16);
        }

        int Item(Graphics g, MobileItem it, int y, int w, int pad)
        {
            int inner = w - pad * 2;
            int ind = Dpi.S(22);
            int rowH = Math.Max(Fonts.Ui.Height, Dpi.S(22)) + Dpi.S(6);
            Color c = Tone(it.Tone);
            int pillW = Draw.Measure(it.Status, Fonts.SmallSemibold).Width + Dpi.S(16);
            int codeW = it.Code.Length > 0 ? Draw.Measure(it.Code, Fonts.MonoSmall).Width + 2 : 0;
            int nameRoom = inner - ind - pillW - Dpi.S(10) - (codeW > 0 ? codeW + Dpi.S(10) : 0);
            if (nameRoom < Dpi.S(90) && codeW > 0) { codeW = 0; nameRoom = inner - ind - pillW - Dpi.S(10); }
            nameRoom = Math.Max(Dpi.S(40), nameRoom);
            int noteH = it.Note.Length > 0 ? Draw.WrapHeight(it.Note, Fonts.Small, inner - ind) + 2 : 0;
            if (g != null)
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (SolidBrush b = new SolidBrush(c)) g.FillEllipse(b, pad + Dpi.S(4), y + (rowH - Dpi.S(8)) / 2, Dpi.S(8), Dpi.S(8));
                Draw.Text(g, Fit.Text(it.Name, Fonts.Ui, nameRoom), Fonts.Ui, new Rectangle(pad + ind, y, nameRoom, rowH), T.Text, Draw.Line);
                RectangleF pill = new RectangleF(w - pad - pillW, y + (rowH - Dpi.S(20)) / 2f, pillW, Dpi.S(20));
                Shapes.Fill(g, pill, Dpi.S(10), Theme.Mix(T.Card, c, T.IsDark ? 0.22f : 0.14f));
                Draw.Text(g, it.Status, Fonts.SmallSemibold, Rectangle.Round(pill), Theme.Readable(c, Theme.Mix(T.Card, c, T.IsDark ? 0.22f : 0.14f)), Mid);
                if (codeW > 0) Draw.Text(g, it.Code, Fonts.MonoSmall, new Rectangle(w - pad - pillW - Dpi.S(10) - codeW, y, codeW, rowH), T.Text3, Draw.Line | TextFormatFlags.Right);
                if (noteH > 0) Draw.Text(g, it.Note, Fonts.Small, new Rectangle(pad + ind, y + rowH - Dpi.S(3), inner - ind, noteH), T.Text2, Draw.Wrap);
            }
            return y + rowH + (noteH > 0 ? noteH - Dpi.S(3) + Dpi.S(4) : 0);
        }

        void PaintChevron(Graphics g, int cx, int cy, bool open)
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            float s = Dpi.S(4);
            using (Pen p = new Pen(T.Text2, 1.8f))
            {
                p.StartCap = p.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                p.LineJoin = System.Drawing.Drawing2D.LineJoin.Round;
                if (open) g.DrawLines(p, new PointF[] { new PointF(cx, cy - s / 2), new PointF(cx + s, cy + s / 2), new PointF(cx + s * 2, cy - s / 2) });
                else g.DrawLines(p, new PointF[] { new PointF(cx + s / 2, cy - s), new PointF(cx + s * 1.5f, cy), new PointF(cx + s / 2, cy + s) });
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(T.Card);
            Run(e.Graphics, Width);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool over = false;
            foreach (KeyValuePair<Rectangle, string> h in hits) if (h.Key.Contains(e.Location)) { over = true; break; }
            Cursor = over ? Cursors.Hand : Cursors.Default;
            base.OnMouseMove(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left || view == null) return;
            foreach (KeyValuePair<Rectangle, string> h in hits)
                if (h.Key.Contains(e.Location))
                {
                    foreach (MobileSection s in view.Sections) if (s.Key == h.Value) Over[s.Key] = !IsOpen(s);
                    Invalidate();
                    if (SectionToggled != null) SectionToggled(h.Value);
                    return;
                }
        }
    }

    // The details of the chosen phone, at the right of the list: the name, what it is, the facts, the sections, and the
    // buttons Open in Intune, Copy details and Refresh this. It folds to a narrow strip like the details of Watch.
    public sealed class MobileDetailPanel : Panel, IThemed
    {
        public readonly FlatButton bIntune = new FlatButton("Open in Intune", null);
        public readonly FlatButton bCopy = new FlatButton("Copy details", null);
        public readonly FlatButton bRefresh = new FlatButton("Refresh this", null);
        // Puts the endpoints, statuses and Graph's codes of this phone's reads on the clipboard (no phone, user, id or token).
        public readonly FlatButton bDiag = new FlatButton("Copy diagnostics", null);
        // Sign in again, for a part that could not be read for a missing permission.
        public readonly FlatButton bSignIn = new FlatButton("Sign in again", null);
        public readonly MobileFoldButton Fold = new MobileFoldButton("Hide details");
        readonly MobileDetailCanvas canvas = new MobileDetailCanvas();
        readonly Panel scroll = new Panel();
        readonly Panel foot = new Panel();
        readonly Panel head = new Panel();
        Theme theme = Theme.Light();
        MobileDetailView view;
        bool folded;
        string shownId;
        public string EmptyText = "Choose a phone to see its apps, profiles and compliance.";
        public event EventHandler FoldToggled;

        public static int FoldedWidth { get { return Dpi.S(40); } }

        public MobileDetailPanel()
        {
            DoubleBuffered = true;
            AccessibleName = "Phone details";
            AccessibleRole = AccessibleRole.Grouping;
            head.Dock = DockStyle.Top;
            head.Height = Dpi.S(52);
            head.Paint += delegate (object s, PaintEventArgs e) { PaintHead(e.Graphics); };
            head.Controls.Add(Fold);
            head.Resize += delegate { Fold.Location = new Point(head.Width - Fold.Width - Dpi.S(10), Dpi.S(10)); };
            Fold.Click += delegate { if (FoldToggled != null) FoldToggled(this, EventArgs.Empty); };
            scroll.Dock = DockStyle.Fill;
            scroll.AutoScroll = true;
            canvas.Dock = DockStyle.Top;
            scroll.Controls.Add(canvas);
            scroll.Resize += delegate { Relay(); };
            foot.Dock = DockStyle.Bottom;
            foot.Height = Dpi.S(52);
            foot.Paint += delegate (object s, PaintEventArgs e) { using (Pen p = new Pen(theme.Divider)) e.Graphics.DrawLine(p, 0, 0, foot.Width, 0); };
            foreach (FlatButton b in new FlatButton[] { bIntune, bCopy, bDiag, bRefresh, bSignIn })
            {
                b.Compact = true;
                b.Outline = true;
                b.AutoWidth();
                foot.Controls.Add(b);
            }
            bSignIn.Visible = false;
            bDiag.Visible = false;
            foot.Resize += delegate { LayFoot(); };
            canvas.SectionToggled += delegate { Relay(); };
            Controls.Add(scroll);
            Controls.Add(foot);
            Controls.Add(head);
            ThemedScroll.Attach(scroll, delegate { return theme; });
        }

        public bool Folded
        {
            get { return folded; }
            set
            {
                if (folded == value) return;
                folded = value;
                Fold.Direction = folded ? 0 : 1;
                Fold.AccessibleName = folded ? "Show details" : "Hide details";
                scroll.Visible = foot.Visible = !folded;
                head.Invalidate();
                head.Height = folded ? Dpi.S(52) : Dpi.S(52);
                if (!folded) Relay();
                Invalidate();
            }
        }

        public string ShownId { get { return shownId; } }

        public MobileDetailView View
        {
            get { return view; }
        }

        // Shows a phone (null: the empty text). Opening another phone puts the sections back to their defaults and the top in view.
        public void Set(MobileDetailView v)
        {
            string id = v != null ? v.Id : null;
            if (id != shownId)
            {
                canvas.Over.Clear();
                scroll.AutoScrollPosition = new Point(0, 0);
            }
            shownId = id;
            view = v;
            canvas.View = v;
            bool on = v != null;
            bIntune.Visible = bCopy.Visible = bRefresh.Visible = on;
            bDiag.Visible = on && v.DiagText.Length > 0;
            bSignIn.Visible = on && NeedsConsent(v);
            LayFoot();
            Relay();
            head.Invalidate();
        }

        static bool NeedsConsent(MobileDetailView v)
        {
            foreach (string p in v.Problems) if (p.IndexOf("Read.All", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        void Relay()
        {
            int w = Math.Max(Dpi.S(180), scroll.ClientSize.Width);
            int h = canvas.Measure(w);
            canvas.Height = Math.Max(h, 1);
            scroll.AutoScrollMinSize = new Size(0, h);
            canvas.Invalidate();
        }

        // The height the panel needs for a width, for a layout that stacks it under the list.
        public int Measure(int width)
        {
            return head.Height + canvas.Measure(Math.Max(Dpi.S(180), width)) + foot.Height;
        }

        void LayFoot()
        {
            int x = Dpi.S(12), y = (foot.Height - bIntune.Height) / 2;
            foreach (FlatButton b in new FlatButton[] { bCopy, bDiag, bRefresh, bSignIn, bIntune })
            {
                if (!b.Visible) continue;
                b.Location = new Point(x, y);
                x += b.Width + Dpi.S(8);
            }
        }

        public void ApplyTheme(Theme t)
        {
            theme = t;
            BackColor = t.Card;
            head.BackColor = foot.BackColor = scroll.BackColor = canvas.BackColor = t.Card;
            canvas.ApplyTheme(t);
            Fold.ApplyTheme(t);
            foreach (FlatButton b in new FlatButton[] { bIntune, bCopy, bDiag, bRefresh, bSignIn }) b.ApplyTheme(t);
            Invalidate(true);
        }

        void PaintHead(Graphics g)
        {
            g.Clear(theme.Card);
            if (folded) return;
            int pad = Dpi.S(Math.Max(0, 16));
            if (view == null)
            {
                Draw.Text(g, EmptyText, Fonts.Ui, new Rectangle(pad, 0, head.Width - pad - Dpi.S(50), head.Height), theme.Text3, Draw.Line);
                return;
            }
            Draw.Text(g, Fit.Text(view.Title, Fonts.Heading, head.Width - pad - Dpi.S(50)), Fonts.Heading, new Rectangle(pad, 0, head.Width - pad - Dpi.S(50), head.Height), theme.Text, Draw.Line);
        }

        public void SetEmpty(string text)
        {
            if (text != null) EmptyText = text;
            Set(null);
        }
    }
}
