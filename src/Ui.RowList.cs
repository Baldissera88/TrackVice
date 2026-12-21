namespace TrackVice
{
    using System;
    using System.Drawing;
    using System.Windows.Forms;

    // A list that paints its rows itself, for the phones of Mobile and the items of Watch. The control is only as high as its
    // place in the window and paints the rows in sight at the scroll position, so the number of rows is not limited: Windows
    // stops at 32,767 pixels for a control that is as high as all of its rows. Where the rows are is RowMap's work.
    public abstract class RowListPanel : Panel, IThemed
    {
        protected readonly RowMap Map = new RowMap();
        protected Theme T = Theme.Light();
        int hover = -1;
        public string EmptyText = "";

        protected RowListPanel(string name)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            AutoScroll = true;
            Font = Fonts.Ui;
            AccessibleRole = AccessibleRole.List;
            AccessibleName = name;
            ThemedScroll.Attach(this, delegate { return T; });
            Resize += delegate { Relay(); };
        }

        // ---------- what a list gives ----------

        protected abstract int Rows { get; }
        // 0: the row is folded away.
        protected abstract int HeightOf(int k);
        protected abstract void PaintRow(Graphics g, int k, Rectangle r, bool hot);
        // A click, or the default action of a screen reader.
        protected abstract void Press(int k);
        protected abstract void Key(KeyEventArgs e);
        // The row the keys work from, or -1.
        protected abstract int CursorRow { get; }
        protected abstract bool IsChosen(int k);
        // What a screen reader says of a row.
        protected abstract string Say(int k);

        // ---------- place and scrolling ----------

        protected int ScrollY
        {
            get { return -AutoScrollPosition.Y; }
            set { AutoScrollPosition = new Point(0, Math.Max(0, value)); }
        }

        // Where a row is in the window now.
        Rectangle RowRect(int k)
        {
            return new Rectangle(0, Map.Top(k) - ScrollY, DisplayRectangle.Width, Map.Height(k));
        }

        // Lays the rows out again and keeps the scroll position.
        protected void Relay()
        {
            int y = ScrollY;
            Map.Lay(Rows, HeightOf);
            AutoScrollMinSize = new Size(0, Map.Total);
            PerformLayout();
            y = Map.Clamp(y, ClientSize.Height);
            if (y != ScrollY) ScrollY = y;
            Invalidate();
        }

        protected void ScrollTo(int k)
        {
            int y = ScrollY, to = Map.Reveal(k, y, ClientSize.Height);
            if (to != y) ScrollY = to;
        }

        public void FocusList() { Focus(); }

        // Tells a screen reader that the keys are on another row.
        protected void SayFocus()
        {
            int k = CursorRow;
            int i = k < 0 || k >= Map.Count ? -1 : Map.PlaceOf(k);
            if (i >= 0 && Focused && IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.Focus, i);
        }

        // ---------- painting ----------

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Rectangle clip = e.ClipRectangle;
            g.Clear(T.Card);
            int w = DisplayRectangle.Width;
            if (Map.Count == 0)
            {
                Draw.Text(g, EmptyText, Fonts.Ui, new Rectangle(Dpi.S(16), Dpi.S(16), w - Dpi.S(32), Fonts.Ui.Height + 2), T.Text3, Draw.Line);
                return;
            }
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            for (int i = Map.FirstInSight(ScrollY + clip.Top); i < Map.ShownCount; i++)
            {
                int k = Map.Shown(i);
                Rectangle r = RowRect(k);
                if (r.Top >= clip.Bottom) break;
                PaintRow(g, k, r, k == hover);
            }
        }

        // The frame around the row the keys are on.
        protected void PaintFocus(Graphics g, Rectangle r)
        {
            using (Pen p = new Pen(T.Accent, 2f)) g.DrawRectangle(p, 1, r.Top + 1, r.Width - 3, r.Height - 3);
        }

        public virtual void ApplyTheme(Theme t)
        {
            T = t;
            Theme.CornerScale = t.Corners;
            BackColor = t.Card;
            Invalidate();
        }

        // ---------- mouse and keys ----------

        void SetHover(int k)
        {
            if (k == hover) return;
            hover = k;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int k = Map.At(e.Y + ScrollY);
            Cursor = k >= 0 ? Cursors.Hand : Cursors.Default;
            SetHover(k);
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { SetHover(-1); base.OnMouseLeave(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            int k = Map.At(e.Y + ScrollY);
            if (k < 0) return;
            Focus();
            Press(k);
        }

        protected override bool IsInputKey(Keys k)
        {
            switch (k & Keys.KeyCode)
            {
                case Keys.Up: case Keys.Down: case Keys.Left: case Keys.Right: case Keys.Home: case Keys.End: case Keys.PageUp: case Keys.PageDown: case Keys.Enter: case Keys.Space: return true;
            }
            return base.IsInputKey(k);
        }

        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); Key(e); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        // ---------- screen readers ----------

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            PaintedAccessible a = new PaintedAccessible(this, AccessibleRole.List);
            a.Count = delegate { return Map.ShownCount; };
            a.ItemName = delegate (int i) { return Say(Map.Shown(i)); };
            a.ItemBounds = delegate (int i) { return RowRect(Map.Shown(i)); };
            a.ItemSelected = delegate (int i) { return IsChosen(Map.Shown(i)); };
            a.Pick = delegate (int i) { Press(Map.Shown(i)); };
            a.FocusedItem = delegate { int k = CursorRow; return k < 0 || k >= Map.Count ? -1 : Map.PlaceOf(k); };
            a.ValueText = delegate { return Map.Count == 0 ? EmptyText : ""; };
            return a;
        }
    }
}
