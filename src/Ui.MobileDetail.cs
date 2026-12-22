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
            TabStop = true;
            AccessibleRole = AccessibleRole.Grouping;
            AccessibleName = "Phone details";
        }

        // The section the keys are on, by its place in the view.
        int cursor;
        // Asks the panel around it: show this part (a top and a height), or go to a place in pages (-1 up, 1 down) or to an end.
        public event Action<int, int> ShowPart;
        public event Action<Keys> ScrollKey;

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            PaintedAccessible a = new PaintedAccessible(this, AccessibleRole.Grouping);
            a.ItemRole = AccessibleRole.OutlineItem;
            a.Count = delegate { return Heads; };
            a.ItemName = delegate (int i) { return MobileMarks.SaySection(view.Sections[i], IsOpen(view.Sections[i])); };
            a.ItemBounds = delegate (int i) { return i < hits.Count ? hits[i].Key : Rectangle.Empty; };
            a.ItemSelected = delegate (int i) { return i == cursor; };
            a.Pick = delegate (int i) { cursor = i; Toggle(i); };
            a.FocusedItem = delegate { return Heads == 0 ? -1 : cursor; };
            a.ValueText = delegate { return MobileMarks.SayDetails(view, IsOpen); };
            return a;
        }

        // The section heads that are painted.
        int Heads { get { return view == null ? 0 : view.Sections.Count; } }

        void Toggle(int i)
        {
            if (i < 0 || i >= Heads) return;
            MobileSection s = view.Sections[i];
            Over[s.Key] = !IsOpen(s);
            Invalidate();
            if (SectionToggled != null) SectionToggled(s.Key);
            if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.NameChange, i);
        }

        void GoTo(int i)
        {
            cursor = i;
            Invalidate();
            // The places of the heads for the folds as they are now.
            Run(null, Width);
            if (i < hits.Count && ShowPart != null) ShowPart(hits[i].Key.Top, hits[i].Key.Height);
            if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.Focus, i);
        }

        protected override bool IsInputKey(Keys k)
        {
            switch (k & Keys.KeyCode)
            {
                case Keys.Up: case Keys.Down: case Keys.Left: case Keys.Right: case Keys.Home: case Keys.End: case Keys.PageUp: case Keys.PageDown: case Keys.Enter: case Keys.Space: return true;
            }
            return base.IsInputKey(k);
        }

        // Up and Down go from section to section, Enter and Space open or fold one, Left folds and Right opens it. Page Up,
        // Page Down, Home and End scroll; so do Up and Down past the first and the last section.
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            int n = Heads;
            cursor = Math.Max(0, Math.Min(cursor, n - 1));
            switch (e.KeyCode)
            {
                case Keys.Up:
                    e.Handled = true;
                    if (cursor > 0) GoTo(cursor - 1); else if (ScrollKey != null) ScrollKey(Keys.Up);
                    break;
                case Keys.Down:
                    e.Handled = true;
                    if (cursor + 1 < n) GoTo(cursor + 1); else if (ScrollKey != null) ScrollKey(Keys.Down);
                    break;
                case Keys.Left:
                case Keys.Right:
                    e.Handled = true;
                    if (n > 0 && IsOpen(view.Sections[cursor]) != (e.KeyCode == Keys.Right)) { Toggle(cursor); GoTo(cursor); }
                    break;
                case Keys.Enter:
                case Keys.Space:
                    e.Handled = true;
                    if (n > 0) { Toggle(cursor); GoTo(cursor); }
                    break;
                case Keys.PageUp:
                case Keys.PageDown:
                case Keys.Home:
                case Keys.End:
                    e.Handled = true;
                    if (ScrollKey != null) ScrollKey(e.KeyCode);
                    break;
            }
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        public MobileDetailView View
        {
            get { return view; }
            set
            {
                if (value == null || view == null || value.Id != view.Id) cursor = 0;
                view = value;
            }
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
            hits.Clear();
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
            foreach (MobileSection s in view.Sections)
            {
                if (g != null) using (Pen p = new Pen(T.Divider)) g.DrawLine(p, pad, y, w - pad, y);
                int hh = Dpi.S(36);
                bool open = IsOpen(s);
                hits.Add(new KeyValuePair<Rectangle, string>(new Rectangle(0, y, w, hh), s.Key));
                if (g != null)
                {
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
                // How the read of this part stands: being read, waiting for Microsoft Graph, or read at another time.
                if (s.Status.Length > 0)
                {
                    int sh = Draw.WrapHeight(s.Status, Fonts.Small, inner - Dpi.S(22)) + 2;
                    if (g != null)
                    {
                        if (s.StatusWaits)
                        {
                            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                            using (SolidBrush b = new SolidBrush(T.WarnFg)) g.FillEllipse(b, pad + Dpi.S(4), y + (Fonts.Small.Height - Dpi.S(8)) / 2 + 1, Dpi.S(8), Dpi.S(8));
                        }
                        Draw.Text(g, s.Status, Fonts.Small, new Rectangle(pad + Dpi.S(22), y, inner - Dpi.S(22), sh), s.StatusWaits ? T.Text2 : T.Text3, Draw.Wrap);
                    }
                    y += sh + Dpi.S(s.Items.Count == 0 && s.Empty.Length == 0 ? 10 : 6);
                }
                if (s.Items.Count == 0 && s.Empty.Length == 0) continue;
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
            // The focus: a frame around the section the keys are on, or around all of it while there is no section.
            if (!Focused || view == null) return;
            Rectangle f = cursor < hits.Count ? hits[cursor].Key : ClientRectangle;
            using (Pen p = new Pen(T.Accent, 2f)) e.Graphics.DrawRectangle(p, f.X + Dpi.S(4), f.Y + 2, f.Width - Dpi.S(8), f.Height - 4);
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
            Focus();
            for (int i = 0; i < hits.Count; i++)
                if (hits[i].Key.Contains(e.Location)) { cursor = i; Toggle(i); return; }
        }
    }

    // A scrolling panel that stays where it is when the control in it gets the focus. Windows Forms would scroll to the top of it.
    // The details before a phone is opened: a quiet picture of a phone and one line, in the middle of the panel.
    sealed class MobileEmptyNote : Control
    {
        public Theme T = Theme.Light();
        public string Words = "";

        public MobileEmptyNote()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            TabStop = false;
            AccessibleRole = AccessibleRole.StaticText;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(T.Card);
            int pad = Dpi.S(24), w = Math.Max(Dpi.S(60), Math.Min(Width - pad * 2, Dpi.S(300)));
            if (Width < Dpi.S(90) || Height < Dpi.S(24)) return;
            int th = Draw.WrapHeight(Words, Fonts.Ui, w) + 2;
            int circle = Dpi.S(56), gap = Dpi.S(14);
            // A short panel has only the words.
            bool icon = Height >= circle + gap + th + Dpi.S(32);
            int all = (icon ? circle + gap : 0) + th;
            // A little above the middle, where the eye rests.
            int y = Math.Max(Dpi.S(8), (Height - all) * 2 / 5);
            if (icon)
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                RectangleF c = new RectangleF((Width - circle) / 2f, y, circle, circle);
                using (SolidBrush b = new SolidBrush(Theme.Mix(T.Card, T.Text3, 0.14f))) g.FillEllipse(b, c);
                // The phone: an outline, a line for the speaker and a dot for the button.
                float pw = Dpi.S(16), ph = Dpi.S(28);
                RectangleF phone = new RectangleF(c.X + (circle - pw) / 2f, c.Y + (circle - ph) / 2f, pw, ph);
                Color ink = Theme.Readable(T.Text3, Theme.Mix(T.Card, T.Text3, 0.14f));
                Shapes.Stroke(g, phone, Dpi.S(4), ink, 1.6f);
                using (Pen p = new Pen(ink, 1.6f))
                {
                    p.StartCap = p.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                    g.DrawLine(p, phone.X + pw / 2f - Dpi.S(2), phone.Bottom - Dpi.S(5), phone.X + pw / 2f + Dpi.S(2), phone.Bottom - Dpi.S(5));
                }
                y += circle + gap;
            }
            Draw.Text(g, Words, Fonts.Ui, new Rectangle((Width - w) / 2, y, w, th), T.Text3, Draw.Wrap | TextFormatFlags.HorizontalCenter);
        }
    }

    sealed class StillPanel : Panel
    {
        protected override Point ScrollToControl(Control activeControl) { return DisplayRectangle.Location; }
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
        readonly StillPanel scroll = new StillPanel();
        readonly MobileEmptyNote emptyNote = new MobileEmptyNote();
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
            head.Resize += delegate { Fold.Location = new Point(head.Width - Fold.Width - Dpi.S(10), Dpi.S(10)); LayFoot(); };
            Fold.Click += delegate { if (FoldToggled != null) FoldToggled(this, EventArgs.Empty); };
            scroll.Dock = DockStyle.Fill;
            scroll.AutoScroll = true;
            canvas.Dock = DockStyle.Top;
            scroll.Controls.Add(canvas);
            scroll.Resize += delegate { Relay(); };
            foot.Dock = DockStyle.Bottom;
            foot.Height = Dpi.S(52);
            // No line over buttons that are not there.
            foot.Paint += delegate (object s, PaintEventArgs e) { if (view == null) return; using (Pen p = new Pen(theme.Divider)) e.Graphics.DrawLine(p, 0, 0, foot.Width, 0); };
            emptyNote.Dock = DockStyle.Fill;
            emptyNote.Words = EmptyText;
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
            canvas.ShowPart += delegate (int top, int height)
            {
                int y = -scroll.AutoScrollPosition.Y, view = scroll.ClientSize.Height;
                if (top < y) ScrollBody(top);
                else if (top + height > y + view) ScrollBody(top + height - view);
            };
            canvas.ScrollKey += delegate (Keys k)
            {
                int y = -scroll.AutoScrollPosition.Y, view = scroll.ClientSize.Height, line = Dpi.S(40), page = Math.Max(line, view - line);
                ScrollBody(k == Keys.Home ? 0 : k == Keys.End ? canvas.Height : k == Keys.PageUp ? y - page : k == Keys.PageDown ? y + page : k == Keys.Up ? y - line : y + line);
            };
            Controls.Add(emptyNote);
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
                scroll.Visible = !folded && view != null;
                emptyNote.Visible = !folded && view == null;
                foreach (FlatButton b in new FlatButton[] { bIntune, bCopy, bDiag, bRefresh, bSignIn }) b.Visible = !folded && Wanted(b);
                LayFoot();
                head.Invalidate();
                head.Height = folded ? Dpi.S(52) : Dpi.S(52);
                if (!folded) Relay();
                Invalidate();
            }
        }

        void ScrollBody(int y)
        {
            scroll.AutoScrollPosition = new Point(0, Math.Max(0, Math.Min(y, canvas.Height - scroll.ClientSize.Height)));
        }

        bool tight;

        // In a short window the buttons sit beside the name, so the details keep their room.
        public bool Tight
        {
            get { return tight; }
            set { if (tight == value) return; tight = value; LayFoot(); head.Invalidate(); }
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
            // Nothing opened: the words stand in the middle, with the picture of a phone.
            emptyNote.Words = EmptyText;
            emptyNote.AccessibleName = EmptyText;
            emptyNote.Visible = v == null && !folded;
            scroll.Visible = v != null && !folded;
            emptyNote.Invalidate();
            foot.Invalidate();
            bool on = v != null;
            foreach (FlatButton b in new FlatButton[] { bIntune, bCopy, bRefresh }) Want(b, on);
            Want(bDiag, on && v.DiagText.Length > 0);
            Want(bSignIn, on && NeedsConsent(v));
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
            FlatButton[] all = new FlatButton[] { bCopy, bDiag, bRefresh, bSignIn, bIntune };
            int need = 0;
            foreach (FlatButton b in all) if (Wanted(b)) need += b.Width + Dpi.S(8);
            headButtons = tight && !folded && view != null && need > 0 && head.Width - Dpi.S(16) - Dpi.S(50) - need >= Dpi.S(80) ? need : 0;
            Panel into = headButtons > 0 ? head : foot;
            foreach (FlatButton b in all) if (b.Parent != into) into.Controls.Add(b);
            // No phone is open: there is nothing the buttons could act on, so their bar is not drawn either.
            foot.Visible = !folded && headButtons == 0 && view != null;
            if (headButtons > 0)
            {
                int hx = head.Width - Dpi.S(50) - need, hy = (head.Height - bIntune.Height) / 2;
                foreach (FlatButton b in all)
                {
                    if (!Wanted(b)) continue;
                    b.Location = new Point(hx, hy);
                    hx += b.Width + Dpi.S(8);
                }
                return;
            }
            // At the foot the buttons take a second row when one does not hold them: none is cut off.
            int left = Dpi.S(12), rowH = Dpi.S(40), x = left, row = 0;
            int room = Math.Max(Dpi.S(120), foot.Width - left);
            foreach (FlatButton b in all)
            {
                if (!Wanted(b)) continue;
                if (x > left && x + b.Width > room) { row++; x = left; }
                b.Location = new Point(x, Dpi.S(6) + row * rowH + (rowH - b.Height) / 2);
                x += b.Width + Dpi.S(8);
            }
            int fh = Dpi.S(12) + (row + 1) * rowH;
            if (foot.Height != fh) foot.Height = fh;
        }

        // The width the buttons take in the head; 0 when they are at the foot.
        int headButtons;
        readonly HashSet<FlatButton> wanted = new HashSet<FlatButton>();

        // Visible of a control is false while its parent is hidden, so what is wanted is kept here.
        bool Wanted(FlatButton b) { return wanted.Contains(b); }

        void Want(FlatButton b, bool on)
        {
            if (on) wanted.Add(b); else wanted.Remove(b);
            b.Visible = on && !folded;
        }

        public void ApplyTheme(Theme t)
        {
            theme = t;
            BackColor = t.Card;
            head.BackColor = foot.BackColor = scroll.BackColor = canvas.BackColor = emptyNote.BackColor = t.Card;
            emptyNote.T = t;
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
            // Nothing opened: the body says so (MobileEmptyNote).
            if (view == null) return;
            int tw = head.Width - pad - Dpi.S(50) - headButtons;
            Draw.Text(g, Fit.Text(view.Title, Fonts.Heading, tw), Fonts.Heading, new Rectangle(pad, 0, tw, head.Height), theme.Text, Draw.Line);
        }

        public void SetEmpty(string text)
        {
            if (text != null) EmptyText = text;
            Set(null);
        }
    }
}
