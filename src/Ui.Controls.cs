namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.ComponentModel;
    using System.Drawing;
    using System.Drawing.Drawing2D;
    using System.Reflection;
    using System.Text;
    using System.Windows.Forms;

    public interface IThemed
    {
        void ApplyTheme(Theme t);
    }

    // Catches exceptions from event handlers and reports them in the window instead of failing.
    public static class Safe
    {
        public static Action<Exception> Reporter;
        public static Action<string> Status;

        public static void Report(Exception ex)
        {
            // Kept in errors.log on this PC too, so there is something to send when the status line has gone (ErrorLog).
            if (ex != null) ErrorLog.Write(ErrorLog.ErrorKind, ex, DateTime.Now, Program.Version);
            try { if (Reporter != null && ex != null) Reporter(ex); } catch (Exception) { }
        }

        public static void Say(string text)
        {
            try { if (Status != null) Status(text); } catch (Exception) { }
        }

        public static EventHandler Wrap(EventHandler h)
        {
            return delegate (object s, EventArgs e)
            {
                try { h(s, e); }
                catch (Exception ex) { Report(ex); }
            };
        }

        public static void Run(Action a)
        {
            try { a(); }
            catch (Exception ex) { Report(ex); }
        }
    }

    public static class Menus
    {
        public static ContextMenuStrip New(Theme t)
        {
            ContextMenuStrip m = new ContextMenuStrip();
            Prepare(m, t);
            return m;
        }

        public static void Prepare(ContextMenuStrip m, Theme t)
        {
            m.Items.Clear();
            m.Renderer = new ToolStripProfessionalRenderer(new MenuColors(t));
            m.BackColor = t.Card;
            m.ForeColor = t.Text;
            m.Font = Fonts.Ui;
            m.ShowImageMargin = false;
        }

        public static ToolStripMenuItem Add(ContextMenuStrip m, string text, EventHandler click)
        {
            ToolStripMenuItem i = new ToolStripMenuItem(text, null, Safe.Wrap(click));
            i.ForeColor = m.ForeColor;
            i.Padding = new Padding(Dpi.S(4), Dpi.S(3), Dpi.S(4), Dpi.S(3));
            m.Items.Add(i);
            return i;
        }

        // An entry that is shown but not offered yet: greyed out, with Coming later at the right where shortcuts go.
        public static void Later(ToolStripMenuItem i)
        {
            i.Enabled = false;
            // Dimmed by hand too: a menu with its own colours does not always grey a disabled entry.
            if (i.Owner != null) i.ForeColor = Theme.Mix(i.ForeColor, i.Owner.BackColor, 0.5f);
            i.ShortcutKeyDisplayString = Features.ComingLater;
            i.ShowShortcutKeys = true;
            i.ToolTipText = Features.HostedLater;
        }

        // A small heading over a group of entries. It cannot be chosen.
        public static ToolStripLabel Header(ContextMenuStrip m, string text, Color color)
        {
            ToolStripLabel l = new ToolStripLabel(text);
            l.Font = Fonts.SmallSemibold;
            l.ForeColor = color;
            l.Padding = new Padding(Dpi.S(4), Dpi.S(6), Dpi.S(4), Dpi.S(2));
            m.Items.Add(l);
            return l;
        }

        public static void Separator(ContextMenuStrip m)
        {
            if (m.Items.Count > 0 && !(m.Items[m.Items.Count - 1] is ToolStripSeparator)) m.Items.Add(new ToolStripSeparator());
        }

        // Text that gives access, such as a viewer link or a customer code, is kept out of the clipboard history of Windows.
        public static bool Copy(string text)
        {
            return Copy(text, SecretClip.Holds(text));
        }

        public static bool Copy(string text, bool secret)
        {
            if (string.IsNullOrEmpty(text)) return false;
            try
            {
                if (secret) Clipboard.SetDataObject(SecretClip.Data(text), true);
                else Clipboard.SetText(text);
                Safe.Say("Copied to the clipboard.");
                return true;
            }
            catch (Exception)
            {
                Safe.Say("The clipboard is busy. Try again.");
                return false;
            }
        }
    }

    // A slim bar that glides while TrackVice reads the device: a segment that stretches out and catches up, over a
    // faint track. With animations off it is the track with a still segment in the middle.
    public sealed class BusyBar : FlatControl
    {
        readonly Timer timer = new Timer();
        readonly System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch();
        bool running;
        const int CycleMs = 1500;

        public BusyBar()
        {
            Height = Dpi.S(3);
            TabStop = false;
            SetStyle(ControlStyles.Selectable, false);
            timer.Interval = 16;
            timer.Tick += delegate { Invalidate(); };
        }

        public bool Running
        {
            get { return running; }
            set
            {
                if (running == value) return;
                running = value;
                if (value) { clock.Reset(); clock.Start(); if (Fx.On) timer.Start(); }
                else { clock.Stop(); timer.Stop(); }
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(T.Bg);
            if (!running) return;
            float h = Height;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush b = new SolidBrush(Theme.Mix(T.Bg, T.Accent, 0.18f))) g.FillRectangle(b, 0, 0, Width, h);
            float x0 = Width * 0.35f, x1 = Width * 0.65f;
            if (timer.Enabled)
            {
                float p = (clock.ElapsedMilliseconds % CycleMs) / (float)CycleMs;
                float head = Fx.EaseInOut(Math.Min(1f, p / 0.8f));
                float tail = Fx.EaseInOut(Math.Max(0f, (p - 0.2f) / 0.8f));
                x0 = Math.Max(0, tail * (Width + h) - h);
                x1 = Math.Min(Width, head * (Width + h) - h);
            }
            if (x1 - x0 < 1) return;
            Shapes.Fill(g, new RectangleF(x0, 0, x1 - x0, h), h / 2f, T.Accent);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) timer.Dispose();
            base.Dispose(disposing);
        }
    }

    static class Shapes
    {
        public static GraphicsPath Round(RectangleF r, float rad)
        {
            return Fixed(r, rad * Theme.CornerScale);
        }

        // A rounded rectangle whatever the theme, such as the TrackVice mark.
        public static GraphicsPath Fixed(RectangleF r, float rad)
        {
            GraphicsPath p = new GraphicsPath();
            float d = rad * 2;
            if (d <= 0 || r.Width < d || r.Height < d)
            {
                p.AddRectangle(r);
                return p;
            }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void Fill(Graphics g, RectangleF r, float rad, Color c)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = Round(r, rad))
            using (SolidBrush b = new SolidBrush(c)) g.FillPath(b, p);
        }

        public static void Stroke(Graphics g, RectangleF r, float rad, Color c, float w)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = Round(r, rad))
            using (Pen pen = new Pen(c, w)) g.DrawPath(pen, p);
        }
    }

    // What a screen reader sees of a control TrackVice paints itself: its role, state and value, and for a row of
    // choices (tabs, segments, settings subjects, themes) each choice as an item that can be selected.
    public sealed class PaintedAccessible : Control.ControlAccessibleObject
    {
        readonly Control owner;
        readonly AccessibleRole role;
        public Func<AccessibleStates> States;
        public Func<string> ValueText;
        public MethodInvoker Act;
        public string ActName = "Press";
        public Func<int> Count;
        public Func<int, string> ItemName;
        public Func<int, Rectangle> ItemBounds;
        public Func<int, bool> ItemSelected;
        public Action<int> Pick;
        public AccessibleRole ItemRole = AccessibleRole.ListItem;
        // The item the arrow keys are on, when that is not the selected one (null: the selected item has the focus).
        public Func<int> FocusedItem;

        public PaintedAccessible(Control owner, AccessibleRole role) : base(owner)
        {
            this.owner = owner;
            this.role = role;
        }

        public override AccessibleRole Role
        {
            get { return owner.AccessibleRole != AccessibleRole.Default ? owner.AccessibleRole : role; }
        }

        public override AccessibleStates State
        {
            get
            {
                AccessibleStates s = base.State;
                try { if (States != null) s |= States(); }
                catch (Exception) { }
                return s;
            }
        }

        public override string Value
        {
            get
            {
                try { if (ValueText != null) return ValueText(); }
                catch (Exception) { }
                return base.Value;
            }
            set { base.Value = value; }
        }

        public override string DefaultAction
        {
            get { return Act != null ? ActName : base.DefaultAction; }
        }

        public override void DoDefaultAction()
        {
            if (Act != null) Safe.Run(delegate { Act(); });
            else base.DoDefaultAction();
        }

        int Items
        {
            get
            {
                try { return Count != null ? Count() : -1; }
                catch (Exception) { return 0; }
            }
        }

        bool HasFocus(int i, bool on)
        {
            if (FocusedItem == null) return on;
            try { return FocusedItem() == i; }
            catch (Exception) { return on; }
        }

        public override AccessibleObject GetFocused()
        {
            if (FocusedItem == null || !owner.Focused) return base.GetFocused();
            int i;
            try { i = FocusedItem(); }
            catch (Exception) { return base.GetFocused(); }
            return i >= 0 && i < Items ? new Item(this, i) : base.GetFocused();
        }

        public override int GetChildCount()
        {
            return Count != null ? Items : base.GetChildCount();
        }

        public override AccessibleObject GetChild(int index)
        {
            if (Count == null) return base.GetChild(index);
            return index >= 0 && index < Items ? new Item(this, index) : null;
        }

        sealed class Item : AccessibleObject
        {
            readonly PaintedAccessible list;
            readonly int i;

            public Item(PaintedAccessible list, int i)
            {
                this.list = list;
                this.i = i;
            }

            bool On
            {
                get
                {
                    try { return list.ItemSelected != null && list.ItemSelected(i); }
                    catch (Exception) { return false; }
                }
            }

            public override string Name
            {
                get
                {
                    try { return list.ItemName != null ? AccessText.Item(list.ItemName(i), i, list.Items) : ""; }
                    catch (Exception) { return ""; }
                }
                set { }
            }

            public override AccessibleRole Role { get { return list.ItemRole; } }
            public override AccessibleObject Parent { get { return list; } }

            public override AccessibleStates State
            {
                get
                {
                    AccessibleStates s = AccessibleStates.Selectable | AccessibleStates.Focusable;
                    if (On) s |= list.ItemRole == AccessibleRole.RadioButton || list.ItemRole == AccessibleRole.CheckButton ? AccessibleStates.Checked : AccessibleStates.Selected;
                    if (list.owner.Focused && list.HasFocus(i, On)) s |= AccessibleStates.Focused;
                    return s;
                }
            }

            public override Rectangle Bounds
            {
                get
                {
                    try { return list.ItemBounds != null && list.owner.IsHandleCreated ? list.owner.RectangleToScreen(list.ItemBounds(i)) : Rectangle.Empty; }
                    catch (Exception) { return Rectangle.Empty; }
                }
            }

            public override string DefaultAction { get { return "Select"; } }

            public override void DoDefaultAction()
            {
                if (list.Pick != null) Safe.Run(delegate { list.Pick(i); });
            }

            public override void Select(AccessibleSelection flags)
            {
                if ((flags & (AccessibleSelection.TakeSelection | AccessibleSelection.AddSelection)) != 0) DoDefaultAction();
                if ((flags & AccessibleSelection.TakeFocus) != 0) list.owner.Focus();
            }
        }
    }

    public class FlatControl : Control, IThemed
    {
        protected Theme T = Theme.Light();
        protected bool hover, down;

        public FlatControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            Font = Fonts.Ui;
        }

        public virtual void ApplyTheme(Theme t)
        {
            T = t;
            Theme.CornerScale = t.Corners;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { down = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
    }

    public sealed class FlatButton : FlatControl
    {
        // The most the face is high, in pixels. 0: as high as the control. The face then sits at the bottom.
        public int MaxFace;
        public string Glyph;
        public bool Primary;
        public bool Checked;
        public bool Compact;
        // The three looks: Primary is filled with the accent, for the one main action; Outline has a thin border, for
        // buttons that sit alone and must look like buttons; neither is the quiet one, which shows only on hover.
        public bool Outline;
        // A quiet button, such as in the header: soft text, a pill on hover and an accent underline when it is the active one.
        public bool Quiet;
        readonly Tween fade;

        public FlatButton(string text, string glyph)
        {
            fade = new Tween(delegate { Invalidate(); }, 140);
            // A screen reader announces it as a button with its text.
            AccessibleRole = AccessibleRole.PushButton;
            Text = text;
            Glyph = glyph;
            Cursor = Cursors.Hand;
            Height = Dpi.S(32);
            TabStop = true;
            AutoWidth();
        }

        public void PerformClick()
        {
            OnClick(EventArgs.Empty);
        }

        public void AutoWidth()
        {
            int w = Dpi.S(Compact ? 10 : 14) * 2;
            if (!string.IsNullOrEmpty(Text)) w += TextRenderer.MeasureText(Text, Fonts.Ui).Width;
            if (HasGlyph) w += Dpi.S(string.IsNullOrEmpty(Text) ? 18 : 24);
            Width = Math.Max(w, Dpi.S(32));
        }

        bool HasGlyph
        {
            get { return Fonts.Icons != null && !string.IsNullOrEmpty(Glyph); }
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            // A button with only an icon gets its name from its tooltip (MainForm.Tip) or from the code that makes it:
            // an icon character means nothing to a screen reader.
            if (!string.IsNullOrEmpty(Text)) AccessibleName = Text;
            else if (AccessText.OnlyIcon(AccessibleName)) AccessibleName = null;
            AutoWidth();
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { fade.To(1f); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { fade.To(0f); base.OnMouseLeave(e); }

        // A button that is hidden or turned off under the mouse gets no mouse-leave, and must not come back lit.
        protected override void OnVisibleChanged(EventArgs e) { if (!Visible) Unlight(); base.OnVisibleChanged(e); }
        protected override void OnEnabledChanged(EventArgs e) { if (!Enabled) Unlight(); Invalidate(); base.OnEnabledChanged(e); }

        void Unlight()
        {
            hover = false;
            down = false;
            fade.Snap(0f);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) fade.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Bg);
            // In a footer that grew for a long message the button keeps its own height, at the bottom.
            int top = MaxFace > 0 && Height > MaxFace ? Height - MaxFace : 0, fh = Height - top;
            RectangleF r = new RectangleF(0.5f, top + 0.5f, Width - 1.5f, fh - 1.5f);
            float rad = Dpi.S(8);
            float t = Enabled ? fade.Value : 0f;
            Color fg = T.Text;
            if (Primary)
            {
                Color fill = !Enabled ? T.Divider : down ? Theme.Mix(T.Accent, T.Card, 0.18f) : Theme.Mix(T.Accent, T.AccentHover, t);
                Shapes.Fill(g, r, rad, fill);
                fg = Enabled ? T.OnAccent : T.Text3;
            }
            else if (Quiet)
            {
                if (down && Enabled) Shapes.Fill(g, r, rad, T.Pressed);
                else if (t > 0.01f) Shapes.Fill(g, r, rad, Color.FromArgb((int)(255 * t), T.Hover));
                fg = !Enabled ? T.Text3 : Checked ? T.Text : hover ? T.Text : T.Text2;
                if (Checked)
                {
                    using (SolidBrush ub = new SolidBrush(T.Accent))
                    {
                        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                        int inset = Dpi.S(Compact ? 10 : 12);
                        g.FillRectangle(ub, inset, Height - Dpi.S(4), Math.Max(Dpi.S(8), Width - inset * 2), Dpi.S(2));
                    }
                }
            }
            else
            {
                if (Checked) Shapes.Fill(g, r, rad, T.AccentSoft);
                else if (down && Enabled) Shapes.Fill(g, r, rad, T.Pressed);
                else if (t > 0.01f) Shapes.Fill(g, r, rad, Color.FromArgb((int)(255 * t), T.Hover));
                if (Checked) Shapes.Stroke(g, r, rad, T.Accent, 1f);
                else if (Outline) Shapes.Stroke(g, r, rad, !Enabled ? T.Divider : Theme.Mix(T.FieldStroke, T.Text3, down ? 1f : t), 1f);
                if (!Enabled) fg = T.Text3;
            }
            int x = Dpi.S(Compact ? 10 : 14);
            if (HasGlyph)
            {
                Rectangle gr = new Rectangle(x - Dpi.S(2), top, Dpi.S(20), fh);
                TextRenderer.DrawText(g, Glyph, Fonts.Icons, gr, Checked && !Primary ? T.Accent : fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                x += Dpi.S(24);
            }
            if (!string.IsNullOrEmpty(Text))
            {
                Rectangle tr = new Rectangle(x, top, Width - x, fh);
                if (!HasGlyph) tr = new Rectangle(0, top, Width, fh);
                TextRenderer.DrawText(g, Text, Fonts.Ui, tr, fg, (HasGlyph ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter) | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            }
            if (Focused && ShowFocusCues) Shapes.Stroke(g, new RectangleF(1.5f, top + 1.5f, Width - 3.5f, fh - 3.5f), rad - 1, Primary ? T.Text : T.Accent, 2f);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { OnClick(EventArgs.Empty); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    }

    public sealed class TabStrip : FlatControl
    {
        readonly List<string> tabs = new List<string>();
        readonly List<Rectangle> hits = new List<Rectangle>();
        int selected, hot = -1;
        public event EventHandler SelectedChanged;
        // The underline slides from where it was drawn last to the selected tab.
        readonly Tween slide;
        float fromX, fromW, drawX, drawW;
        bool haveDraw;

        public TabStrip()
        {
            Height = Dpi.S(38);
            Cursor = Cursors.Hand;
            TabStop = true;
            slide = new Tween(delegate { Invalidate(); }, 180);
            slide.Snap(1f);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) slide.Dispose();
            base.Dispose(disposing);
        }

        public void SetTabs(params string[] names)
        {
            tabs.Clear();
            tabs.AddRange(names);
            Invalidate();
        }

        public void SetText(int i, string text)
        {
            if (i >= 0 && i < tabs.Count && tabs[i] != text)
            {
                tabs[i] = text;
                Invalidate();
            }
        }

        public int Selected
        {
            get { return selected; }
            set
            {
                if (value == selected) return;
                selected = value;
                if (haveDraw && Fx.On) { fromX = drawX; fromW = drawW; slide.Snap(0f); slide.To(1f); }
                Invalidate();
                if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
                if (SelectedChanged != null) SelectedChanged(this, EventArgs.Empty);
            }
        }

        // Left and Right go to the tab beside, Home and End to the first and last; Ctrl+Tab in the window does the same.
        protected override bool IsInputKey(Keys keyData)
        {
            Keys k = keyData & Keys.KeyCode;
            return k == Keys.Left || k == Keys.Right || k == Keys.Home || k == Keys.End || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            int to = -1;
            if (e.Modifiers == Keys.None)
            {
                if (e.KeyCode == Keys.Left) to = KeyNav.Step(tabs.Count, selected, NavKey.Previous, false);
                else if (e.KeyCode == Keys.Right) to = KeyNav.Step(tabs.Count, selected, NavKey.Next, false);
                else if (e.KeyCode == Keys.Home) to = KeyNav.Step(tabs.Count, selected, NavKey.First, false);
                else if (e.KeyCode == Keys.End) to = KeyNav.Step(tabs.Count, selected, NavKey.Last, false);
            }
            if (to >= 0) { Selected = to; e.Handled = true; }
            base.OnKeyDown(e);
        }

        // The next or the previous tab, round from the last to the first: Ctrl+Tab and Ctrl+Shift+Tab.
        public void Cycle(bool forward)
        {
            int to = KeyNav.Step(tabs.Count, selected, forward ? NavKey.Next : NavKey.Previous, true);
            if (to >= 0) Selected = to;
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            PaintedAccessible a = new PaintedAccessible(this, AccessibleRole.PageTabList);
            a.ItemRole = AccessibleRole.PageTab;
            a.Count = delegate { return tabs.Count; };
            a.ItemName = delegate (int i) { return tabs[i]; };
            a.ItemBounds = delegate (int i) { return i < hits.Count ? hits[i] : Rectangle.Empty; };
            a.ItemSelected = delegate (int i) { return i == selected; };
            a.Pick = delegate (int i) { Selected = i; };
            a.ValueText = delegate { return selected >= 0 && selected < tabs.Count ? tabs[selected] : ""; };
            return a;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(T.Bg);
            hits.Clear();
            int x = Dpi.S(16);
            int total = x, pad = Dpi.S(20);
            for (int i = 0; i < tabs.Count; i++) total += TextRenderer.MeasureText(tabs[i], i == selected ? Fonts.UiSemibold : Fonts.Ui).Width + pad + Dpi.S(4);
            if (total > Width) pad = Dpi.S(8);
            for (int i = 0; i < tabs.Count; i++)
            {
                Font f = i == selected ? Fonts.UiSemibold : Fonts.Ui;
                int w = TextRenderer.MeasureText(tabs[i], f).Width + pad;
                Rectangle r = new Rectangle(x, 0, w, Height);
                hits.Add(r);
                if (i == hot && i != selected) Shapes.Fill(g, new RectangleF(r.X, Dpi.S(4), r.Width, Height - Dpi.S(12)), Dpi.S(8), T.Hover);
                if (i == selected && Focused && ShowFocusCues) Shapes.Stroke(g, new RectangleF(r.X + 1.5f, Dpi.S(4) + 0.5f, r.Width - 3f, Height - Dpi.S(12)), Dpi.S(8), T.Accent, 2f);
                TextRenderer.DrawText(g, tabs[i], f, new Rectangle(r.X, 0, r.Width, Height - Dpi.S(4)), i == selected ? T.Text : T.Text2, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                if (i == selected)
                {
                    float tx = r.X + Dpi.S(10), tw = r.Width - Dpi.S(20);
                    if (slide.Value < 1f && haveDraw)
                    {
                        float k = slide.Value;
                        drawX = fromX + (tx - fromX) * k;
                        drawW = fromW + (tw - fromW) * k;
                    }
                    else { drawX = tx; drawW = tw; }
                    haveDraw = true;
                }
                x += w + Dpi.S(4);
            }
            using (Pen p = new Pen(T.Divider)) g.DrawLine(p, 0, Height - 1, Width, Height - 1);
            if (haveDraw && selected >= 0 && selected < tabs.Count) Shapes.Fill(g, new RectangleF(drawX, Height - Dpi.S(4), drawW, Dpi.S(3)), Dpi.S(1.5f), T.Accent);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = -1;
            for (int i = 0; i < hits.Count; i++) if (hits[i].Contains(e.Location)) h = i;
            if (h != hot) { hot = h; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hot = -1;
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            for (int i = 0; i < hits.Count; i++) if (hits[i].Contains(e.Location)) Selected = i;
            base.OnMouseClick(e);
        }
    }

    public sealed class Column<T>
    {
        public string Header;
        public Func<T, string> Text;
        public int Width;
        public bool Mono;
        // Aligns the column to the right, for numbers, times and durations.
        bool right;
        public bool Right
        {
            get { return right; }
            set
            {
                right = value;
                if (GridColumn == null) return;
                GridColumn.DefaultCellStyle.Alignment = value ? DataGridViewContentAlignment.MiddleRight : DataGridViewContentAlignment.NotSet;
                GridColumn.HeaderCell.Style.Alignment = value ? DataGridViewContentAlignment.MiddleRight : DataGridViewContentAlignment.NotSet;
            }
        }
        // Sorts by this text instead of the shown one, for example seconds for a duration.
        public Func<T, string> SortKey;
        internal DataGridViewColumn GridColumn;
        bool fill;

        // The column takes a share of the width that is left. It can be set after the column was added.
        public bool Fill
        {
            get { return fill; }
            set
            {
                fill = value;
                if (GridColumn == null) return;
                GridColumn.AutoSizeMode = value ? DataGridViewAutoSizeColumnMode.Fill : DataGridViewAutoSizeColumnMode.NotSet;
                if (value) GridColumn.FillWeight = Width;
                GridColumn.MinimumWidth = Dpi.S(value ? ColumnFit.FillFloor(Width) : 40);
            }
        }

        public Column(string header, int width, Func<T, string> text)
        {
            Header = header;
            Width = width;
            Text = text;
        }
    }

    // A themed, virtual, sortable grid over a list.
    public sealed class Table<T> : IThemed where T : class
    {
        public readonly DataGridView Grid = new DataGridView();
        readonly List<Column<T>> columns = new List<Column<T>>();
        List<T> rows = new List<T>();
        int sortCol = -1;
        bool sortDesc;
        Theme theme = Theme.Light();
        public Func<T, Color> ForeColor;
        public event EventHandler SelectionChanged;
        // Adds the items for the selected row after Copy cell and Copy row.
        public Action<ContextMenuStrip, T> MenuExtras;
        // Shown in the grid when it has no rows.
        public string EmptyText;
        // For lists whose rows are new objects at every read: what tells that two are the same (KeptRow).
        public Func<T, string> KeyOf;
        readonly KeptRow keptRow = new KeptRow();
        bool settling;
        int menuCol = -1;
        int hotRow = -1;

        public Table()
        {
            Grid.CellMouseEnter += delegate (object s, DataGridViewCellEventArgs e) { SetHot(e.RowIndex); };
            Grid.MouseLeave += delegate { SetHot(-1); };
            Grid.HandleCreated += delegate { Draw.ScrollTheme(Grid, theme); };
            try
            {
                PropertyInfo db = typeof(DataGridView).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic);
                if (db != null) db.SetValue(Grid, true, null);
            }
            catch (Exception) { }
            Grid.ClipboardCopyMode = DataGridViewClipboardCopyMode.Disable;
            Grid.KeyDown += delegate (object s, KeyEventArgs e)
            {
                if (e.Control && e.KeyCode == Keys.C)
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    T r = Current;
                    // What a list copies has passwords, keys and tokens hidden, as the details copy it.
                    if (r != null) Menus.Copy(LaunchGuard.Hide(RowText(r)));
                }
            };
            Grid.CellMouseDown += delegate (object s, DataGridViewCellMouseEventArgs e)
            {
                if (e.Button != MouseButtons.Right || e.RowIndex < 0 || e.RowIndex >= rows.Count || e.ColumnIndex < 0) return;
                menuCol = e.ColumnIndex;
                try { Grid.CurrentCell = Grid.Rows[e.RowIndex].Cells[e.ColumnIndex]; } catch (Exception) { }
            };
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Opening += delegate (object s, CancelEventArgs e)
            {
                try
                {
                    BuildMenu(menu);
                    if (menu.Items.Count == 0) e.Cancel = true;
                }
                catch (Exception ex)
                {
                    e.Cancel = true;
                    Safe.Report(ex);
                }
            };
            Grid.ContextMenuStrip = menu;
            Grid.Paint += delegate (object s, PaintEventArgs e)
            {
                if (rows.Count > 0 || string.IsNullOrEmpty(EmptyText)) return;
                Rectangle r = new Rectangle(Dpi.S(24), Grid.ColumnHeadersHeight + Dpi.S(28), Math.Max(0, Grid.ClientSize.Width - Dpi.S(48)), Dpi.S(90));
                TextRenderer.DrawText(e.Graphics, EmptyText, Fonts.Ui, r, theme.Text3, TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            };
            Grid.VirtualMode = true;
            Grid.ReadOnly = true;
            Grid.AllowUserToAddRows = false;
            Grid.AllowUserToDeleteRows = false;
            Grid.AllowUserToResizeRows = false;
            Grid.AllowUserToOrderColumns = true;
            Grid.RowHeadersVisible = false;
            Grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            Grid.MultiSelect = false;
            Grid.BorderStyle = BorderStyle.None;
            Grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            Grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            Grid.EnableHeadersVisualStyles = false;
            Grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            Grid.ColumnHeadersHeight = Dpi.S(32);
            Grid.RowTemplate.Height = Dpi.S(30);
            Grid.Dock = DockStyle.Fill;
            Grid.StandardTab = true;
            Grid.ShowCellToolTips = true;
            Grid.CellValueNeeded += delegate (object s, DataGridViewCellValueEventArgs e)
            {
                e.Value = Short(Cell(e.RowIndex, e.ColumnIndex), 300);
            };
            Grid.CellToolTipTextNeeded += delegate (object s, DataGridViewCellToolTipTextNeededEventArgs e)
            {
                string v = Cell(e.RowIndex, e.ColumnIndex);
                if (v != null && v.Length > 40) e.ToolTipText = Txt.Short(v, 1000);
            };
            Grid.CellFormatting += delegate (object s, DataGridViewCellFormattingEventArgs e)
            {
                if (e.RowIndex < 0 || e.RowIndex >= rows.Count) return;
                if (e.RowIndex == hotRow && !Grid.Rows[e.RowIndex].Selected) e.CellStyle.BackColor = theme.Hover;
                if (ForeColor == null) return;
                try
                {
                    Color c = ForeColor(rows[e.RowIndex]);
                    if (!c.IsEmpty)
                    {
                        e.CellStyle.ForeColor = Theme.Readable(c, e.RowIndex == hotRow ? theme.Hover : theme.Card);
                        e.CellStyle.SelectionForeColor = Theme.Readable(c, theme.AccentSoft);
                    }
                }
                catch (Exception) { }
            };
            Grid.ColumnHeaderMouseClick += delegate (object s, DataGridViewCellMouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                try
                {
                    T keep = Current;
                    if (sortCol == e.ColumnIndex) sortDesc = !sortDesc;
                    else { sortCol = e.ColumnIndex; sortDesc = false; }
                    Sort();
                    for (int i = 0; i < Grid.Columns.Count; i++)
                        Grid.Columns[i].HeaderCell.SortGlyphDirection = i == sortCol ? (sortDesc ? SortOrder.Descending : SortOrder.Ascending) : SortOrder.None;
                    Grid.Invalidate();
                    Select(keep);
                }
                catch (Exception ex) { Safe.Report(ex); }
            };
            Grid.SelectionChanged += delegate
            {
                if (settling) return;
                if (Current != null) keptRow.Forget();
                RaiseSelection();
            };
            Grid.DataError += delegate (object s, DataGridViewDataErrorEventArgs e) { e.ThrowException = false; };
        }

        void SetHot(int row)
        {
            if (row == hotRow) return;
            int old = hotRow;
            hotRow = row;
            try
            {
                if (old >= 0 && old < Grid.RowCount) Grid.InvalidateRow(old);
                if (row >= 0 && row < Grid.RowCount) Grid.InvalidateRow(row);
            }
            catch (Exception) { }
        }

        void RaiseSelection()
        {
            try { if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty); }
            catch (Exception ex) { Safe.Report(ex); }
        }

        string Cell(int row, int col)
        {
            if (row < 0 || row >= rows.Count || col < 0 || col >= columns.Count) return "";
            try { return columns[col].Text(rows[row]) ?? ""; }
            catch (Exception) { return ""; }
        }

        static string Short(string v, int max)
        {
            return string.IsNullOrEmpty(v) ? "" : Txt.Short(v, max);
        }

        // The row as tab-separated text, in the column order on screen.
        public string RowText(T r)
        {
            int i = rows.IndexOf(r);
            List<string> parts = new List<string>();
            foreach (DataGridViewColumn c in Ordered()) parts.Add(Cell(i, c.Index).Replace("\t", " ").Replace("\r", " ").Replace("\n", " "));
            return string.Join("\t", parts.ToArray());
        }

        List<DataGridViewColumn> Ordered()
        {
            List<DataGridViewColumn> list = new List<DataGridViewColumn>();
            foreach (DataGridViewColumn c in Grid.Columns) if (c.Visible) list.Add(c);
            list.Sort(delegate (DataGridViewColumn a, DataGridViewColumn b) { return a.DisplayIndex.CompareTo(b.DisplayIndex); });
            return list;
        }

        public string AllText()
        {
            StringBuilder b = new StringBuilder();
            List<string> head = new List<string>();
            foreach (DataGridViewColumn c in Ordered()) head.Add(c.HeaderText);
            b.Append(string.Join("\t", head.ToArray())).Append("\r\n");
            foreach (T r in rows) b.Append(RowText(r)).Append("\r\n");
            return b.ToString();
        }

        void BuildMenu(ContextMenuStrip m)
        {
            Menus.Prepare(m, theme);
            T row = Current;
            int col = menuCol >= 0 ? menuCol : Grid.CurrentCell != null ? Grid.CurrentCell.ColumnIndex : 0;
            menuCol = -1;
            if (row != null)
            {
                string cell = Cell(rows.IndexOf(row), col);
                Menus.Add(m, "Copy cell", delegate { Menus.Copy(LaunchGuard.Hide(cell)); }).Enabled = cell.Length > 0;
                Menus.Add(m, "Copy row  (Ctrl+C)", delegate { Menus.Copy(LaunchGuard.Hide(RowText(row))); });
            }
            if (rows.Count > 0) Menus.Add(m, "Copy all rows", delegate { Menus.Copy(LaunchGuard.Hide(AllText())); });
            if (row != null && MenuExtras != null)
            {
                Menus.Separator(m);
                MenuExtras(m, row);
            }
            if (m.Items.Count > 0 && m.Items[m.Items.Count - 1] is ToolStripSeparator) m.Items.RemoveAt(m.Items.Count - 1);
        }

        public void Add(Column<T> c)
        {
            columns.Add(c);
            DataGridViewTextBoxColumn col = new DataGridViewTextBoxColumn();
            col.HeaderText = c.Header;
            col.SortMode = DataGridViewColumnSortMode.Programmatic;
            col.Width = Dpi.S(c.Width);
            col.MinimumWidth = Dpi.S(40);
            if (c.Fill)
            {
                col.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
                col.FillWeight = c.Width;
                col.MinimumWidth = Dpi.S(ColumnFit.FillFloor(c.Width));
            }
            if (c.Mono) col.DefaultCellStyle.Font = Fonts.Mono;
            c.GridColumn = col;
            if (c.Right) c.Right = true;
            Grid.Columns.Add(col);
        }

        public Column<T> Col(string header, int width, Func<T, string> text)
        {
            Column<T> c = new Column<T>(header, width, text);
            Add(c);
            return c;
        }

        public List<T> Rows
        {
            get { return rows; }
        }

        // The row that was selected went away with the last read. None is selected then, and a page does not choose one.
        public bool SelectedIsGone
        {
            get { return keptRow.Gone; }
        }

        // The user asked for other rows (a search, a chip): the row that is gone does not matter any more.
        public void ForgetSelected()
        {
            keptRow.Forget();
        }

        // SetRows for rows that are new objects at every read. The selected row and the place of the scroll bar stay.
        void SetRowsByKey(List<T> list)
        {
            T was = Current;
            string key = was == null ? null : KeyOf(was);
            int top = Grid.FirstDisplayedScrollingRowIndex, old = Grid.RowCount;
            settling = true;
            try
            {
                rows = list ?? new List<T>();
                Sort();
                if (rows.Count < old) Grid.Rows.Clear();
                if (Grid.RowCount != rows.Count) Grid.RowCount = rows.Count;
                int at = keptRow.Find(key, rows.Count, delegate (int i) { return KeyOf(rows[i]); });
                if (at >= 0) Select(rows[at]);
                else if (keptRow.Gone)
                {
                    Grid.CurrentCell = null;
                    Grid.ClearSelection();
                }
                if ((at >= 0 || keptRow.Gone) && top >= 0 && rows.Count > 0) Grid.FirstDisplayedScrollingRowIndex = Math.Min(top, rows.Count - 1);
            }
            catch (InvalidOperationException) { }
            finally { settling = false; }
            Grid.Invalidate();
            RaiseSelection();
        }

        public void SetRows(List<T> list)
        {
            if (KeyOf != null) { SetRowsByKey(list); return; }
            T keep = Current;
            rows = list ?? new List<T>();
            Sort();
            bool kept = keep != null && rows.Contains(keep);
            int old = Grid.RowCount;
            if (kept && rows.Count >= old)
            {
                // The selected row stays: only the rows that came are added, and the grid reads the values of all of them
                // again when it paints. Making 50,000 rows anew on every refresh took seconds.
                if (rows.Count > old) Grid.RowCount = rows.Count;
            }
            else
            {
                // Rows.Clear is what RowCount = 0 does in .NET; Mono removes the rows one at a time instead, which with
                // 50,000 events took minutes.
                Grid.Rows.Clear();
                Grid.RowCount = rows.Count;
            }
            Grid.Invalidate();
            if (kept) Select(keep);
            else RaiseSelection();
        }

        void Sort()
        {
            if (sortCol < 0 || sortCol >= columns.Count) return;
            Func<T, string> f = columns[sortCol].SortKey ?? columns[sortCol].Text;
            bool desc = sortDesc;
            List<KeyValuePair<string, T>> keyed = new List<KeyValuePair<string, T>>(rows.Count);
            foreach (T r in rows)
            {
                string k;
                try { k = f(r) ?? ""; } catch (Exception) { k = ""; }
                keyed.Add(new KeyValuePair<string, T>(k, r));
            }
            keyed.Sort(delegate (KeyValuePair<string, T> a, KeyValuePair<string, T> b)
            {
                int c = CellOrder.Compare(a.Key, b.Key);
                return desc ? -c : c;
            });
            rows = new List<T>(rows.Count);
            foreach (KeyValuePair<string, T> kv in keyed) rows.Add(kv.Value);
        }

        public T Current
        {
            get
            {
                if (Grid.CurrentCell == null) return null;
                int i = Grid.CurrentCell.RowIndex;
                return i >= 0 && i < rows.Count ? rows[i] : null;
            }
        }

        public void Select(T item)
        {
            int i = item == null ? -1 : rows.IndexOf(item);
            if (i < 0 || Grid.ColumnCount == 0) return;
            try
            {
                int col = 0;
                while (col < Grid.ColumnCount - 1 && !Grid.Columns[col].Visible) col++;
                Grid.CurrentCell = Grid.Rows[i].Cells[col];
                if (i < Grid.FirstDisplayedScrollingRowIndex || i >= Grid.FirstDisplayedScrollingRowIndex + Grid.DisplayedRowCount(false))
                    Grid.FirstDisplayedScrollingRowIndex = Math.Max(0, i - 3);
            }
            catch (Exception) { }
        }

        public void ApplyTheme(Theme t)
        {
            theme = t;
            Grid.BackgroundColor = t.Card;
            Grid.GridColor = t.Divider;
            Grid.DefaultCellStyle.BackColor = t.Card;
            Grid.DefaultCellStyle.ForeColor = t.Text;
            Grid.DefaultCellStyle.SelectionBackColor = t.AccentSoft;
            Grid.DefaultCellStyle.SelectionForeColor = t.Text;
            Grid.DefaultCellStyle.Font = Fonts.Ui;
            Grid.DefaultCellStyle.Padding = new Padding(Dpi.S(6), 0, Dpi.S(4), 0);
            // Zebra stripes are off: the hairlines between rows and the hover colour carry the rows.
            Grid.AlternatingRowsDefaultCellStyle.BackColor = t.Card;
            Grid.AlternatingRowsDefaultCellStyle.SelectionBackColor = t.AccentSoft;
            Grid.ColumnHeadersDefaultCellStyle.BackColor = t.Header;
            Grid.ColumnHeadersDefaultCellStyle.ForeColor = t.Text2;
            Grid.GridColor = t.Divider;
            Grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = t.Header;
            Grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = t.Text2;
            Grid.ColumnHeadersDefaultCellStyle.Font = Fonts.UiSemibold;
            Grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(Dpi.S(6), 0, Dpi.S(4), 0);
            // A header stays on one line: two lines do not fit the header row.
            Grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
            if (Grid.IsHandleCreated) Draw.ScrollTheme(Grid, t);
            Grid.Invalidate();
        }

        public Theme CurrentTheme
        {
            get { return theme; }
        }
    }
}
