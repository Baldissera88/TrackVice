namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Drawing.Drawing2D;
    using System.Runtime.InteropServices;
    using System.Text;
    using System.Windows.Forms;

    public interface IMeasured
    {
        int Measure(int width);
    }

    public static class Draw
    {
        public const TextFormatFlags Line = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding;
        public const TextFormatFlags Wrap = TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPadding;

        public static Size Measure(string s, Font f)
        {
            if (string.IsNullOrEmpty(s)) return new Size(0, f.Height);
            return TextRenderer.MeasureText(s, f, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        }

        public static int WrapHeight(string s, Font f, int width)
        {
            if (string.IsNullOrEmpty(s) || width <= 0) return 0;
            return TextRenderer.MeasureText(s, f, new Size(width, int.MaxValue), Wrap).Height;
        }

        public static void Text(Graphics g, string s, Font f, Rectangle r, Color c, TextFormatFlags flags)
        {
            if (string.IsNullOrEmpty(s) || r.Width <= 0 || r.Height <= 0) return;
            TextRenderer.DrawText(g, s, f, r, c, flags);
        }

        public static void Card(Graphics g, Rectangle bounds, Theme t)
        {
            RectangleF r = new RectangleF(0.5f, 0.5f, bounds.Width - 1.5f, bounds.Height - 1.5f);
            Shapes.Fill(g, r, Dpi.S(10), t.Card);
            Shapes.Stroke(g, r, Dpi.S(10), t.Divider, 1f);
        }

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr hwnd, string app, string ids);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        // The grey words in an empty text box (EM_SETCUEBANNER), shown also while it has the focus. A screen reader
        // reads them as the box's name, unless it has one.
        public static void Cue(TextBox box, string text)
        {
            if (box == null) return;
            if (string.IsNullOrEmpty(box.AccessibleName) && !string.IsNullOrEmpty(text)) box.AccessibleName = text.TrimEnd('…', '.');
            CueText.Set(box, text, delegate (TextBox b, string t) { SendMessage(b.Handle, 0x1501, (IntPtr)1, t); });
        }

        // Native scroll bars follow the theme: the dark ones on dark themes (Windows 10 1809 and later). A grid's own
        // scroll bar controls (the sideways one of a wide table) are told too.
        public static void ScrollTheme(Control c, Theme t)
        {
            try
            {
                if (c == null || !c.IsHandleCreated) return;
                SetWindowTheme(c.Handle, t.IsDark ? "DarkMode_Explorer" : "Explorer", null);
                if (!(c is DataGridView)) return;
                foreach (Control k in c.Controls)
                    if (k is ScrollBar && k.IsHandleCreated) SetWindowTheme(k.Handle, t.IsDark ? "DarkMode_Explorer" : "Explorer", null);
            }
            catch (Exception) { }
        }

        // A Windows control that draws its own scroll bars or drop-down: multi-line text boxes, lists, trees, grids,
        // drop-downs and scrolling panels. Their scroll bars stay light on a dark theme unless they are told.
        public static bool NativeScroller(Control c)
        {
            TextBoxBase tb = c as TextBoxBase;
            if (tb != null) return tb.Multiline;
            if (c is ListBox || c is TreeView || c is ListView || c is DataGridView || c is ComboBox) return true;
            // A grid scrolls with scroll bar controls of its own, which take the theme only when they are told themselves.
            if (c is ScrollBar) return true;
            ScrollableControl sc = c as ScrollableControl;
            return sc != null && !(c is Form) && sc.AutoScroll;
        }

        // Gives the title bar of a form and every native scroll bar and drop-down in it the theme, also those added later,
        // and again when the theme changes (call Restyle then).
        public static void Follow(Form f, Func<Theme> theme)
        {
            f.HandleCreated += delegate { TitleBar(f.Handle, theme()); };
            FollowChildren(f, theme);
        }

        static void FollowChildren(Control parent, Func<Theme> theme)
        {
            parent.ControlAdded += delegate (object s, ControlEventArgs e) { FollowOne(e.Control, theme); };
            foreach (Control c in parent.Controls) FollowOne(c, theme);
        }

        static void FollowOne(Control c, Func<Theme> theme)
        {
            if (c == null || c is ThemedScroll) return;
            if (NativeScroller(c))
            {
                c.HandleCreated += delegate { NativeLook(c, theme()); };
                if (c.IsHandleCreated) NativeLook(c, theme());
            }
            FollowChildren(c, theme);
        }

        static void NativeLook(Control c, Theme t)
        {
            // The drop-down of a ComboBox takes the dark look under another name.
            if (c is ComboBox)
            {
                try { if (c.IsHandleCreated) SetWindowTheme(c.Handle, t.IsDark ? "DarkMode_CFD" : "CFD", null); }
                catch (Exception) { }
                return;
            }
            ScrollTheme(c, t);
        }

        // After a change of theme: the title bar and every native scroll bar and drop-down of the form.
        public static void Restyle(Control root, Theme t)
        {
            Form f = root as Form;
            if (f != null && f.IsHandleCreated) TitleBar(f.Handle, t);
            Walk(root, t);
        }

        static void Walk(Control parent, Theme t)
        {
            foreach (Control c in parent.Controls)
            {
                if (NativeScroller(c)) NativeLook(c, t);
                Walk(c, t);
            }
        }

        public static void Glyph(Graphics g, string glyph, Rectangle r, Color c)
        {
            if (Fonts.Icons == null || string.IsNullOrEmpty(glyph)) return;
            TextRenderer.DrawText(g, glyph, Fonts.Icons, r, c, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        // The TrackVice mark, drawn from the same shapes as the icon (art/icons.py): log lines and a progress ring with a check.
        public static void Mark(Graphics g, RectangleF r)
        {
            GraphicsState st = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            float k = Math.Min(r.Width, r.Height) / 1024f;
            g.TranslateTransform(r.X, r.Y);
            g.ScaleTransform(k, k);
            float w = 40f;
            using (GraphicsPath tile = Shapes.Fixed(new RectangleF(20, 20, 984, 984), 150))
            using (SolidBrush navy = new SolidBrush(Theme.Hex(0x011133)))
                g.FillPath(navy, tile);
            using (Pen cyan = new Pen(Theme.Hex(0x00EEFE), w))
            using (Pen pink = new Pen(Theme.Hex(0xFF199A), w))
            using (SolidBrush dot = new SolidBrush(Theme.Hex(0xFF199A)))
            {
                cyan.StartCap = cyan.EndCap = LineCap.Round;
                pink.StartCap = pink.EndCap = LineCap.Round;
                cyan.LineJoin = pink.LineJoin = LineJoin.Round;
                g.DrawLine(cyan, 155 + w / 2, 358, 420, 358);
                g.DrawLine(cyan, 155 + w / 2, 483, 390, 483);
                g.DrawLine(cyan, 155 + w / 2, 608, 340, 608);
                g.DrawArc(pink, 490, 320, 344, 344, -90, 270);
                g.FillEllipse(dot, 490 - w * 0.95f, 492 - w * 0.95f, w * 1.9f, w * 1.9f);
                g.DrawLines(cyan, new PointF[] { new PointF(596, 494), new PointF(646, 544), new PointF(736, 450) });
            }
            g.Restore(st);
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        public static void TitleBar(IntPtr h, Theme t)
        {
            try
            {
                int dark = t.IsDark ? 1 : 0;
                DwmSetWindowAttribute(h, 20, ref dark, 4);
            }
            catch (Exception) { }
        }
    }

    public sealed class Toggle : FlatControl
    {
        bool on;
        readonly Tween slide;
        public event EventHandler Changed;

        public Toggle()
        {
            TabStop = true;
            Cursor = Cursors.Hand;
            Size = new Size(Dpi.S(96), Dpi.S(32));
            slide = new Tween(delegate { Invalidate(); }, 160);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) slide.Dispose();
            base.Dispose(disposing);
        }

        public bool On
        {
            get { return on; }
            set
            {
                if (on == value) return;
                on = value;
                if (IsHandleCreated && Visible) slide.To(on ? 1f : 0f); else slide.Snap(on ? 1f : 0f);
                Invalidate();
                if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.StateChange, -1);
                if (Changed != null) Changed(this, EventArgs.Empty);
            }
        }

        // A screen reader hears a switch as a check box with its setting's name (SettingRow gives it) and On or Off.
        protected override AccessibleObject CreateAccessibilityInstance()
        {
            PaintedAccessible a = new PaintedAccessible(this, AccessibleRole.CheckButton);
            a.States = delegate { return on ? AccessibleStates.Checked : AccessibleStates.None; };
            a.ValueText = delegate { return on ? "On" : "Off"; };
            a.ActName = "Toggle";
            a.Act = delegate { On = !On; };
            return a;
        }

        protected override void OnClick(EventArgs e)
        {
            On = !On;
            base.OnClick(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space) { e.Handled = true; On = !On; }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Card);
            int w = Dpi.S(40), h = Dpi.S(22);
            RectangleF track = new RectangleF(Width - w - Dpi.S(2), (Height - h) / 2f, w, h);
            string text = on ? "On" : "Off";
            int tw = Draw.Measure(text, Fonts.Ui).Width + 2;
            Draw.Text(g, text, Fonts.Ui, new Rectangle((int)track.X - Dpi.S(12) - tw, 0, tw, Height), T.Text, Draw.Line);
            float k = slide.Value;
            float d = Dpi.S(14) + (hover ? Dpi.S(2) : 0) + (down ? Dpi.S(2) : 0);
            Color offFill = Theme.Mix(T.Field, T.Text3, 0.35f);
            Color fill = Theme.Mix(offFill, hover ? T.AccentHover : T.Accent, k);
            Shapes.Fill(g, track, h / 2f, fill);
            float left = track.X + h / 2f, right = track.Right - h / 2f;
            float cx = left + (right - left) * k;
            Color knob = Theme.Mix(T.IsDark ? T.Text : Color.White, T.OnAccent, k);
            Shapes.Fill(g, new RectangleF(cx - d / 2f, track.Y + (h - d) / 2f, d, d), d / 2f, knob);
            if (Focused && ShowFocusCues) Shapes.Stroke(g, RectangleF.Inflate(track, 3, 3), h / 2f + 3, T.Text, 2f);
        }
    }

    public sealed class Segmented : FlatControl
    {
        readonly string[] items;
        int sel, hot = -1;
        public event EventHandler Changed;
        readonly Tween slide;
        float fromX, fromW, drawX, drawW;
        bool haveDraw;

        protected override void Dispose(bool disposing)
        {
            if (disposing) slide.Dispose();
            base.Dispose(disposing);
        }

        public Segmented(params string[] items)
        {
            slide = new Tween(delegate { Invalidate(); }, 180);
            slide.Snap(1f);
            this.items = items;
            TabStop = true;
            Cursor = Cursors.Hand;
            Height = Dpi.S(32);
            int w = Dpi.S(6);
            for (int i = 0; i < items.Length; i++) w += ItemW(i);
            Width = w;
        }

        int ItemW(int i)
        {
            return Draw.Measure(items[i], Fonts.UiSemibold).Width + Dpi.S(28);
        }

        public int Selected
        {
            get { return sel; }
            set
            {
                if (value < 0 || value >= items.Length || value == sel) return;
                sel = value;
                if (haveDraw && Fx.On) { fromX = drawX; fromW = drawW; slide.Snap(0f); slide.To(1f); }
                Invalidate();
                if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
                if (Changed != null) Changed(this, EventArgs.Empty);
            }
        }

        Rectangle ItemRect(int i)
        {
            int px = Dpi.S(3);
            for (int j = 0; j < i && j < items.Length; j++) px += ItemW(j);
            return new Rectangle(px, 0, i < items.Length ? ItemW(i) : 0, Height);
        }

        // A screen reader hears the choices as radio buttons, the chosen one checked.
        protected override AccessibleObject CreateAccessibilityInstance()
        {
            PaintedAccessible a = new PaintedAccessible(this, AccessibleRole.List);
            a.ItemRole = AccessibleRole.RadioButton;
            a.Count = delegate { return items.Length; };
            a.ItemName = delegate (int i) { return items[i]; };
            a.ItemBounds = ItemRect;
            a.ItemSelected = delegate (int i) { return i == sel; };
            a.Pick = delegate (int i) { Selected = i; };
            a.ValueText = delegate { return sel >= 0 && sel < items.Length ? items[sel] : ""; };
            return a;
        }

        int IndexAt(int x)
        {
            int px = Dpi.S(3);
            for (int i = 0; i < items.Length; i++)
            {
                int w = ItemW(i);
                if (x >= px && x < px + w) return i;
                px += w;
            }
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = IndexAt(e.X);
            if (i != hot) { hot = i; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hot = -1;
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            int i = IndexAt(e.X);
            if (i >= 0 && e.Button == MouseButtons.Left) Selected = i;
        }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys k = keyData & Keys.KeyCode;
            return k == Keys.Left || k == Keys.Right || k == Keys.Home || k == Keys.End || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Left) { Selected = KeyNav.Step(items.Length, sel, NavKey.Previous, false); e.Handled = true; }
            else if (e.KeyCode == Keys.Right) { Selected = KeyNav.Step(items.Length, sel, NavKey.Next, false); e.Handled = true; }
            else if (e.KeyCode == Keys.Home) { Selected = KeyNav.Step(items.Length, sel, NavKey.First, false); e.Handled = true; }
            else if (e.KeyCode == Keys.End) { Selected = KeyNav.Step(items.Length, sel, NavKey.Last, false); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            // Its own colour when one was given, such as in a menu, where the parent is not what is around it.
            g.Clear(BackColor.A == 255 ? BackColor : Parent != null ? Parent.BackColor : T.Card);
            RectangleF outer = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            float orad = outer.Height / 2f;
            Shapes.Fill(g, outer, orad, T.Field);
            Shapes.Stroke(g, outer, orad, T.FieldStroke, 1f);
            int x = Dpi.S(3);
            float ph = Height - Dpi.S(6);
            for (int i = 0; i < items.Length; i++)
            {
                int w = ItemW(i);
                if (i == sel)
                {
                    float tx = x, tw = w;
                    if (slide.Value < 1f && haveDraw)
                    {
                        drawX = fromX + (tx - fromX) * slide.Value;
                        drawW = fromW + (tw - fromW) * slide.Value;
                    }
                    else { drawX = tx; drawW = tw; }
                    haveDraw = true;
                }
                x += w;
            }
            if (haveDraw)
            {
                RectangleF pill = new RectangleF(drawX, Dpi.S(3), drawW, ph);
                Shapes.Fill(g, pill, ph / 2f, Theme.Mix(T.Field, T.Accent, T.IsDark ? 0.24f : 0.14f));
                Shapes.Stroke(g, pill, ph / 2f, Theme.Mix(T.Field, T.Accent, 0.55f), 1f);
            }
            x = Dpi.S(3);
            for (int i = 0; i < items.Length; i++)
            {
                int w = ItemW(i);
                RectangleF r = new RectangleF(x, Dpi.S(3), w, ph);
                if (i != sel && i == hot) Shapes.Fill(g, r, ph / 2f, T.Hover);
                Draw.Text(g, items[i], i == sel ? Fonts.UiSemibold : Fonts.Ui, Rectangle.Round(r), i == sel ? T.Accent : T.Text, Draw.Line | TextFormatFlags.HorizontalCenter);
                x += w;
            }
            if (Focused && ShowFocusCues) Shapes.Stroke(g, outer, orad, T.Text, 2f);
        }
    }

    // Lays out its children side by side, right to left in the order given.
    public sealed class ButtonStrip : Panel, IThemed
    {
        public ButtonStrip(params Control[] items)
        {
            int x = 0, h = 0;
            foreach (Control c in items)
            {
                c.Location = new Point(x, 0);
                x += c.Width + Dpi.S(8);
                h = Math.Max(h, c.Height);
                Controls.Add(c);
            }
            Size = new Size(Math.Max(0, x - Dpi.S(8)), h);
            Natural = Width;
        }

        // The width of the buttons on one line, also while they stand on more.
        public int Natural { get; private set; }

        // Puts the buttons on as many lines as they need in this width, so none is cut off; on one line when they fit.
        public void WrapTo(int width)
        {
            int gap = Dpi.S(8), x = 0, y = 0, line = 0, wide = 0;
            foreach (Control c in Controls)
            {
                if (x > 0 && x + c.Width > width) { x = 0; y += line + gap; line = 0; }
                Point at = new Point(x, y);
                if (c.Location != at) c.Location = at;
                x += c.Width + gap;
                wide = Math.Max(wide, x - gap);
                line = Math.Max(line, c.Height);
            }
            Size s = new Size(wide, y + line);
            if (Size != s) Size = s;
        }

        public void Fit()
        {
            int x = 0;
            foreach (Control c in Controls)
            {
                if (!c.Visible) continue;
                c.Location = new Point(x, (Height - c.Height) / 2);
                x += c.Width + Dpi.S(8);
            }
            Width = Math.Max(0, x - Dpi.S(8));
            Natural = Width;
        }

        public void ApplyTheme(Theme t)
        {
            BackColor = t.Card;
            foreach (Control c in Controls)
            {
                IThemed th = c as IThemed;
                if (th != null) th.ApplyTheme(t);
                else { c.BackColor = t.Field; c.ForeColor = t.Text; }
            }
        }
    }

    public sealed class SettingRow : Panel, IThemed, IMeasured
    {
        Theme theme = Theme.Light();
        public string Glyph, Title, Value;
        string desc;
        public bool MonoDesc;
        public readonly Control Accessory;

        // In the demos, the local paths in it are shown as made-up Windows paths (ShownPath).
        public string Desc
        {
            get { return desc; }
            set { desc = ShownPath.InText(value); }
        }
        // A longer explanation behind a small More link under the description.
        public string More;
        // Marked: changed from its default. Highlight: the setting a search opened.
        public bool Marked, Highlight;
        // Good: the value is a green mark, such as "✓ Made" on a checklist.
        public bool Good;
        // Puts a wide control under the text instead of beside it when the row is too narrow for both.
        public bool WrapAccessory;
        public event EventHandler MoreToggled;
        // Reset beside the changed mark puts back the default of this one setting. Locked: a policy sets it, so no Reset.
        public event EventHandler ResetClicked;
        public bool Locked;
        bool expanded, linkHot, resetHot;
        Rectangle link, resetLink;

        bool ShowReset
        {
            get { return Marked && !Locked && ResetClicked != null; }
        }

        public SettingRow(string glyph, string title, string desc, Control right)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Glyph = glyph;
            Title = title;
            Desc = desc;
            Accessory = right;
            if (right != null)
            {
                Controls.Add(right);
                NameAccessory(right, title, desc);
            }
        }

        // A screen reader names a switch, a choice or a field by the row it is on. A button keeps its own words and gets
        // the row's title as its description, so ten buttons called Open can be told apart.
        static void NameAccessory(Control c, string title, string desc)
        {
            if (string.IsNullOrEmpty(title)) return;
            if (c is FlatButton) { if (string.IsNullOrEmpty(c.AccessibleDescription)) c.AccessibleDescription = title; return; }
            if (c is Toggle || c is Segmented || c is TextBoxBase || c is ComboBox || c is ThemePicker)
            {
                if (string.IsNullOrEmpty(c.AccessibleName)) c.AccessibleName = title;
                if (string.IsNullOrEmpty(c.AccessibleDescription) && !string.IsNullOrEmpty(desc)) c.AccessibleDescription = ShownPath.InText(desc);
            }
        }

        public bool Expanded
        {
            get { return expanded; }
            set { if (expanded == value) return; expanded = value; Invalidate(); if (MoreToggled != null) MoreToggled(this, EventArgs.Empty); }
        }

        int TextX()
        {
            return Fonts.Icons != null && !string.IsNullOrEmpty(Glyph) ? Dpi.S(56) : Dpi.S(20);
        }

        // The narrowest the title and description get beside the control on the right, at 100 %.
        public const int MinTextWidth = 200;

        bool Under(int width)
        {
            ButtonStrip strip = Accessory as ButtonStrip;
            int w = strip != null ? strip.Natural : Accessory != null ? Accessory.Width : 0;
            bool under = Accessory != null && NarrowFit.AccessoryUnder(width - TextX(), w + Dpi.S(32), WrapAccessory, Dpi.S(MinTextWidth));
            // Under the text the buttons have the width of the row, and go on a next line when even that is too little.
            if (strip != null && WrapAccessory && width > 0) strip.WrapTo(under ? Math.Max(Dpi.S(80), width - TextX() - Dpi.S(16)) : int.MaxValue);
            return under;
        }

        int RightW(int width)
        {
            if (Under(width)) return Dpi.S(16);
            if (Accessory != null) return Accessory.Width + Dpi.S(32);
            if (!string.IsNullOrEmpty(Value)) return Math.Min(Draw.Measure(Value, Fonts.Ui).Width + 2, width / 2) + Dpi.S(20);
            return Dpi.S(16);
        }

        Font DescFont
        {
            get { return MonoDesc ? Fonts.MonoSmall : Fonts.Small; }
        }

        bool HasMore
        {
            get { return !string.IsNullOrEmpty(More); }
        }

        int MoreH(int tw)
        {
            if (!HasMore) return 0;
            int h = Dpi.S(2) + Fonts.Small.Height;
            if (expanded) h += Dpi.S(4) + Draw.WrapHeight(More, Fonts.Small, tw);
            return h;
        }

        public int Measure(int width)
        {
            int tw = Math.Max(Dpi.S(80), width - TextX() - RightW(width));
            int h = Dpi.S(14) + Fonts.Ui.Height;
            if (!string.IsNullOrEmpty(Desc)) h += Dpi.S(2) + Draw.WrapHeight(Desc, DescFont, tw);
            h += MoreH(tw);
            if (Under(width)) h += Dpi.S(10) + Accessory.Height;
            h += Dpi.S(14);
            int min = Accessory != null ? Accessory.Height + Dpi.S(24) : Dpi.S(56);
            return Math.Max(min, h);
        }

        public void ApplyTheme(Theme t)
        {
            theme = t;
            BackColor = t.Card;
            IThemed th = Accessory as IThemed;
            if (th != null) th.ApplyTheme(t);
            else if (Accessory != null) { Accessory.BackColor = t.Field; Accessory.ForeColor = t.Text; }
            Invalidate();
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            if (Accessory == null) return;
            if (Under(Width)) Accessory.Location = new Point(TextX(), Height - Dpi.S(14) - Accessory.Height);
            else Accessory.Location = new Point(Width - Dpi.S(16) - Accessory.Width, (Height - Accessory.Height) / 2);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool hot = HasMore && link.Contains(e.Location);
            bool rhot = ShowReset && resetLink.Contains(e.Location);
            if (hot != linkHot || rhot != resetHot) { linkHot = hot; resetHot = rhot; Cursor = hot || rhot ? Cursors.Hand : Cursors.Default; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (linkHot || resetHot) { linkHot = false; resetHot = false; Cursor = Cursors.Default; Invalidate(); }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (HasMore && link.Contains(e.Location)) Expanded = !expanded;
            else if (ShowReset && resetLink.Contains(e.Location))
            {
                resetHot = false;
                Cursor = Cursors.Default;
                EventHandler h = ResetClicked;
                if (h != null) h(this, EventArgs.Empty);
            }
            base.OnMouseClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : theme.Bg);
            Draw.Card(g, ClientRectangle, theme);
            if (Highlight) Shapes.Stroke(g, new RectangleF(1f, 1f, Width - 2.5f, Height - 2.5f), Dpi.S(10), theme.Accent, 2f);
            int s = Dpi.S(20);
            Draw.Glyph(g, Glyph, new Rectangle(Dpi.S(18), (Height - s) / 2, s, s), theme.Text2);
            int tx = TextX();
            int tw = Math.Max(Dpi.S(80), Width - tx - RightW(Width));
            int th = Fonts.Ui.Height;
            int dh = string.IsNullOrEmpty(Desc) ? 0 : Draw.WrapHeight(Desc, DescFont, tw);
            int mh = MoreH(tw);
            int block = th + (dh > 0 ? Dpi.S(2) + dh : 0) + mh;
            int y = Under(Width) ? Dpi.S(14) : (Height - block) / 2;
            Draw.Text(g, Title, Fonts.Ui, new Rectangle(tx, y, tw, th), theme.Text, Draw.Line);
            resetLink = Rectangle.Empty;
            if (Marked)
            {
                int d = Dpi.S(7);
                int x = tx + Math.Min(tw - d, Draw.Measure(Title, Fonts.Ui).Width + Dpi.S(8));
                Shapes.Fill(g, new RectangleF(x, y + (th - d) / 2f, d, d), d / 2f, theme.Accent);
                if (ShowReset)
                {
                    Font rf = resetHot ? new Font(Fonts.Small, FontStyle.Underline) : Fonts.Small;
                    try
                    {
                        int rx = x + d + Dpi.S(8), rw = Draw.Measure("Reset", rf).Width + Dpi.S(4);
                        if (rx + rw <= tx + tw)
                        {
                            resetLink = new Rectangle(rx, y + (th - Fonts.Small.Height) / 2, rw, Fonts.Small.Height);
                            Draw.Text(g, "Reset", rf, resetLink, theme.Accent, Draw.Line);
                        }
                    }
                    finally { if (resetHot) rf.Dispose(); }
                }
            }
            int ly = y + th;
            if (dh > 0)
            {
                Draw.Text(g, Desc, DescFont, new Rectangle(tx, ly + Dpi.S(2), tw, dh + 2), theme.Text2, Draw.Wrap);
                ly += Dpi.S(2) + dh;
            }
            if (HasMore)
            {
                ly += Dpi.S(2);
                if (expanded)
                {
                    int eh = Draw.WrapHeight(More, Fonts.Small, tw);
                    Draw.Text(g, More, Fonts.Small, new Rectangle(tx, ly, tw, eh + 2), theme.Text2, Draw.Wrap);
                    ly += eh + Dpi.S(4);
                }
                string label = expanded ? "Less" : "More";
                Font f = linkHot ? new Font(Fonts.Small, FontStyle.Underline) : Fonts.Small;
                try
                {
                    link = new Rectangle(tx, ly, Draw.Measure(label, f).Width + Dpi.S(4), Fonts.Small.Height);
                    Draw.Text(g, label, f, link, theme.Accent, Draw.Line);
                }
                finally { if (linkHot) f.Dispose(); }
            }
            if (Accessory == null && !string.IsNullOrEmpty(Value))
            {
                int vw = RightW(Width) - Dpi.S(20);
                Draw.Text(g, Value, Good ? Fonts.UiSemibold : Fonts.Ui, new Rectangle(Width - Dpi.S(20) - vw, 0, vw, Height), Good ? theme.OkFg : theme.Text2, Draw.Line | TextFormatFlags.Right);
            }
        }
    }

    public sealed class SectionTitle : FlatControl, IMeasured
    {
        public SectionTitle(string text)
        {
            Text = text;
            TabStop = false;
            SetStyle(ControlStyles.Selectable, false);
            Height = Dpi.S(36);
        }

        public int Measure(int width)
        {
            return Height;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(T.Bg);
            Draw.Text(e.Graphics, Text, Fonts.Heading, new Rectangle(Dpi.S(2), Height - Fonts.Heading.Height - Dpi.S(6), Width, Fonts.Heading.Height + 2), T.Text, Draw.Line);
        }
    }

    public sealed class AboutHero : FlatControl, IMeasured
    {
        public string Version = "", Detail = "", Developer = "", Blurb = "", License = "";

        public AboutHero()
        {
            TabStop = false;
            SetStyle(ControlStyles.Selectable, false);
        }

        int TextX
        {
            get { return Dpi.S(112); }
        }

        public int Measure(int width)
        {
            int bh = Draw.WrapHeight(Blurb, Fonts.Ui, Math.Max(Dpi.S(100), width - TextX - Dpi.S(24)));
            return Math.Max(Dpi.S(128), Dpi.S(22) + Fonts.Title.Height + Dpi.S(4) + Fonts.Ui.Height * 2 + Dpi.S(14) + bh + Dpi.S(10) + Fonts.Small.Height + Dpi.S(22));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(T.Bg);
            Draw.Card(g, ClientRectangle, T);
            Draw.Mark(g, new RectangleF(Dpi.S(24), Dpi.S(24), Dpi.S(68), Dpi.S(68)));
            int tx = TextX, tw = Width - tx - Dpi.S(24);
            int y = Dpi.S(22);
            Draw.Text(g, "TrackVice", Fonts.Title, new Rectangle(tx, y, tw, Fonts.Title.Height), T.Text, Draw.Line);
            y += Fonts.Title.Height + Dpi.S(4);
            Draw.Text(g, Version + "   ·   " + Detail, Fonts.Ui, new Rectangle(tx, y, tw, Fonts.Ui.Height), T.Text2, Draw.Line);
            y += Fonts.Ui.Height;
            string lead = "Developed by";
            int lw = Draw.Measure(lead, Fonts.Ui).Width + Dpi.S(5);
            Draw.Text(g, lead, Fonts.Ui, new Rectangle(tx, y, lw + 2, Fonts.Ui.Height), T.Text2, Draw.Line);
            Draw.Text(g, Developer, Fonts.UiSemibold, new Rectangle(tx + lw, y, Math.Max(0, tw - lw), Fonts.Ui.Height), T.Text, Draw.Line);
            y += Fonts.Ui.Height + Dpi.S(14);
            int bh = Draw.WrapHeight(Blurb, Fonts.Ui, tw);
            Draw.Text(g, Blurb, Fonts.Ui, new Rectangle(tx, y, tw, bh + 2), T.Text, Draw.Wrap);
            y += bh + Dpi.S(10);
            Draw.Text(g, License, Fonts.Small, new Rectangle(tx, y, tw, Fonts.Small.Height + 2), T.Text3, Draw.Line);
        }
    }

    // Two columns: a key (a shortcut or a command) and what it does.
    public sealed class KeyTable : FlatControl, IMeasured
    {
        string[][] rows;
        readonly bool mono;

        public KeyTable(bool monoKeys, params string[][] rows)
        {
            this.rows = rows;
            mono = monoKeys;
            TabStop = false;
            SetStyle(ControlStyles.Selectable, false);
        }

        // New rows, such as a live preview. The page lays out again for the new height.
        public void SetRows(params string[][] r)
        {
            rows = r ?? new string[0][];
            Invalidate();
        }

        Font KeyFont
        {
            get { return mono ? Fonts.Mono : Fonts.SmallSemibold; }
        }

        int KeyW(int width)
        {
            int w = 0;
            foreach (string[] r in rows) w = Math.Max(w, Draw.Measure(r[0], KeyFont).Width + Dpi.S(16));
            return Math.Min(w, width * 3 / 5);
        }

        int RowH(string[] r, int width)
        {
            int dw = Math.Max(Dpi.S(60), width - KeyW(width) - Dpi.S(64));
            return Math.Max(Dpi.S(34), Draw.WrapHeight(r[1], Fonts.Ui, dw) + Dpi.S(14));
        }

        public string AsText()
        {
            StringBuilder b = new StringBuilder();
            foreach (string[] r in rows) b.Append(r[0].PadRight(42)).Append(r[1]).Append("\r\n");
            return b.ToString();
        }

        public int Measure(int width)
        {
            int h = Dpi.S(12);
            foreach (string[] r in rows) h += RowH(r, width);
            return h;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(T.Bg);
            Draw.Card(g, ClientRectangle, T);
            int kw = KeyW(Width);
            int y = Dpi.S(6);
            int dx = Dpi.S(20) + kw + Dpi.S(20);
            foreach (string[] r in rows)
            {
                int h = RowH(r, Width);
                int kh = KeyFont.Height + Dpi.S(6);
                Rectangle key = new Rectangle(Dpi.S(20), y + (h - kh) / 2, Math.Min(kw, Draw.Measure(r[0], KeyFont).Width + Dpi.S(16)), kh);
                Shapes.Fill(g, key, Dpi.S(6), T.CardAlt);
                Shapes.Stroke(g, key, Dpi.S(6), T.Divider, 1f);
                Draw.Text(g, r[0], KeyFont, key, T.Text, Draw.Line | TextFormatFlags.HorizontalCenter);
                int dw = Math.Max(0, Width - dx - Dpi.S(20));
                int dh = Draw.WrapHeight(r[1], Fonts.Ui, dw);
                Draw.Text(g, r[1], Fonts.Ui, new Rectangle(dx, y + (h - dh) / 2, dw, dh + 2), T.Text2, Draw.Wrap);
                y += h;
            }
        }
    }

    // A themed dialog with a scrolling column of cards and a footer, like the settings pages in LogVice.
    public class PageForm : Form
    {
        protected Theme theme;
        readonly Panel scroll = new Panel();
        readonly Panel col = new Panel();
        protected readonly Panel footer = new Panel();
        readonly List<Control> items = new List<Control>();
        protected readonly FlatButton bClose = new FlatButton("Close", null);

        public PageForm(string title, Theme t)
        {
            theme = t;
            Text = title;
            Font = Fonts.Ui;
            Icon = Program.AppIcon();
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            MaximizeBox = false;
            KeyPreview = true;
            Size = new Size(Dpi.S(780), Dpi.S(660));
            MinimumSize = new Size(Dpi.S(620), Dpi.S(420));
            DialogFit.Keep(this);
            BackColor = t.Bg;
            ForeColor = t.Text;
            scroll.Dock = DockStyle.Fill;
            scroll.AutoScroll = true;
            scroll.BackColor = t.Bg;
            col.BackColor = t.Bg;
            scroll.Controls.Add(col);
            scroll.Resize += delegate { Relayout(); };
            footer.Dock = DockStyle.Bottom;
            footer.Height = Dpi.S(60);
            footer.Padding = new Padding(Dpi.S(24), Dpi.S(14), Dpi.S(24), Dpi.S(14));
            footer.BackColor = t.Bg;
            footer.Paint += delegate (object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(theme.Divider)) e.Graphics.DrawLine(p, 0, 0, footer.Width, 0);
            };
            scroll.HandleCreated += delegate { Draw.ScrollTheme(scroll, theme); };
            // The footer grows for a long message. Its buttons do not grow with it.
            int face = footer.Height - footer.Padding.Vertical;
            footer.ControlAdded += delegate (object o, ControlEventArgs e)
            {
                FlatButton fb = e.Control as FlatButton;
                if (fb != null) fb.MaxFace = face;
            };
            bClose.Primary = true;
            bClose.Width = Math.Max(bClose.Width, Dpi.S(96));
            bClose.Dock = DockStyle.Right;
            bClose.Click += delegate { Close(); };
            bClose.ApplyTheme(t);
            footer.Controls.Add(bClose);
            Controls.Add(scroll);
            Controls.Add(footer);
            Draw.Follow(this, delegate { return theme; });
            HookWheel(scroll);
            ThemedScroll.Attach(scroll, delegate { return theme; });
        }

        // A button in the footer, left of the ones already there.
        protected FlatButton AddFooterButton(string text, bool primary, MethodInvoker click)
        {
            FlatButton b = new FlatButton(text, null);
            b.Primary = primary;
            b.AutoWidth();
            b.Width = Math.Max(b.Width + Dpi.S(8), Dpi.S(96));
            b.Dock = DockStyle.Right;
            b.Click += Safe.Wrap(delegate { click(); });
            b.ApplyTheme(theme);
            Panel gap = new Panel();
            gap.Width = Dpi.S(8);
            gap.Dock = DockStyle.Right;
            footer.Controls.Add(gap);
            footer.Controls.Add(b);
            return b;
        }

        public Theme CurrentTheme
        {
            get { return theme; }
        }

        public void Retheme(Theme t)
        {
            theme = t;
            BackColor = scroll.BackColor = col.BackColor = footer.BackColor = t.Bg;
            ForeColor = t.Text;
            foreach (Control c in items) { IThemed th = c as IThemed; if (th != null) th.ApplyTheme(t); }
            foreach (Control c in footer.Controls) { IThemed th = c as IThemed; if (th != null) th.ApplyTheme(t); }
            Draw.Restyle(this, t);
            footer.Invalidate();
            Invalidate(true);
        }

        protected void Add(Control c)
        {
            items.Add(c);
            col.Controls.Add(c);
            IThemed th = c as IThemed;
            if (th != null) th.ApplyTheme(theme);
            if (hooked.Add(c)) HookWheel(c);
        }

        readonly HashSet<Control> hooked = new HashSet<Control>();

        // Takes every card out of the column, for a dialog that shows one of several pages in it.
        protected void ClearItems()
        {
            col.SuspendLayout();
            foreach (Control c in items) col.Controls.Remove(c);
            items.Clear();
            col.ResumeLayout(false);
            scroll.AutoScrollPosition = new Point(0, 0);
        }

        // Scrolls to the end of the column, for screenshots of the lower part of a page.
        public void ScrollToEnd()
        {
            Relayout();
            scroll.AutoScrollPosition = new Point(0, col.Height);
        }

        // Scrolls so that c, which may sit inside a card of the column, is near the top.
        protected void ScrollToChild(Control c)
        {
            if (c == null) return;
            Relayout();
            int y = 0;
            for (Control p = c; p != null && p != col; p = p.Parent) y += p.Top;
            scroll.AutoScrollPosition = new Point(0, Math.Max(0, y - Dpi.S(8)));
        }

        // Scrolls the column so that c is near the top.
        protected void ScrollTo(Control c)
        {
            if (c == null || !items.Contains(c)) return;
            scroll.AutoScrollPosition = new Point(0, Math.Max(0, c.Top - Dpi.S(8)));
        }

        protected void Relayout()
        {
            int pad = Dpi.S(24);
            int w = Math.Max(Dpi.S(240), scroll.ClientSize.Width - pad * 2);
            int y = Dpi.S(8);
            col.SuspendLayout();
            foreach (Control c in items)
            {
                IMeasured m = c as IMeasured;
                int h = m != null ? m.Measure(w) : c.Height;
                if (c is SectionTitle && y > Dpi.S(8)) y += Dpi.S(8);
                c.SetBounds(0, y, w, h);
                y += h + (c is SectionTitle ? Dpi.S(2) : Dpi.S(8));
            }
            col.ResumeLayout(true);
            col.SetBounds(pad, scroll.AutoScrollPosition.Y, w, y + Dpi.S(16));
            foreach (Control c in items) c.Invalidate();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Relayout();
        }

        // Makes the window higher when its page is longer than it shows, as far as the working area of its screen allows,
        // so a question or a card is not hidden below the footer. It never makes the window smaller. What still does not
        // fit scrolls, as before.
        protected void GrowToFit()
        {
            if (IsDisposed || !IsHandleCreated || embedded || WindowState != FormWindowState.Normal) return;
            int more = DialogFit.Grow(col.Height, scroll.ClientSize.Height);
            if (more <= 0) return;
            Rectangle wa;
            try { wa = Screen.FromControl(this).WorkingArea; }
            catch (Exception) { return; }
            int h = Math.Min(wa.Height, Height + more);
            if (h <= Height) return;
            int top = NarrowFit.Inside(Top, h, wa.Top, wa.Height);
            SetBounds(Left, top, Width, h);
        }

        void HookWheel(Control c)
        {
            if (c is NumericUpDown) return;
            c.MouseWheel += delegate (object s, MouseEventArgs e)
            {
                if (s == scroll) return;
                HandledMouseEventArgs h = e as HandledMouseEventArgs;
                if (h != null) h.Handled = true;
                int y = -scroll.AutoScrollPosition.Y - e.Delta / 120 * Dpi.S(80);
                scroll.AutoScrollPosition = new Point(0, Math.Max(0, y));
            };
            foreach (Control k in c.Controls) HookWheel(k);
        }

        protected FlatButton SmallButton(string text, EventHandler click)
        {
            FlatButton b = new FlatButton(text, null);
            b.Compact = true;
            b.AutoWidth();
            b.Width += Dpi.S(8);
            b.Click += Safe.Wrap(click);
            b.ApplyTheme(theme);
            return b;
        }

        bool embedded, ending;

        // True while the form sits inside a page of the new layout (EmbedIn).
        public bool Embedded { get { return embedded; } }

        // Esc, Close or code that calls Close() while embedded. The page decides what that means.
        public event EventHandler LeaveRequested;

        protected void RaiseLeaveRequested()
        {
            EventHandler h = LeaveRequested;
            if (h != null) h(this, EventArgs.Empty);
        }

        // Shows the form inside host, without a title bar or the Close button.
        public void EmbedIn(Control host)
        {
            if (host == null) return;
            embedded = true;
            TopLevel = false;
            FormBorderStyle = FormBorderStyle.None;
            Dock = DockStyle.Fill;
            ShowInTaskbar = false;
            bClose.Visible = false;
            host.Controls.Add(this);
            Show();
        }

        // Runs the closing handlers once, as a close would, then hides the form. Dispose is the caller's.
        public void EndEmbedded()
        {
            if (!embedded || ending) return;
            ending = true;
            try { OnFormClosing(new FormClosingEventArgs(CloseReason.UserClosing, false)); }
            finally { ending = false; }
            Hide();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (embedded && !ending)
            {
                e.Cancel = true;
                RaiseLeaveRequested();
                return;
            }
            base.OnFormClosing(e);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                if (embedded) RaiseLeaveRequested();
                else Close();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    // The settings TrackVice keeps, with the choices the Settings page offers.
    public static class Settings
    {
        public static readonly int[] Histories = { 6, 24, 72, 168, 720, 0 };
        public static readonly string[] HistoryNames = { "6 h", "24 h", "3 d", "7 d", "30 d", "Since install" };
        public static readonly string[] HistoryLong = { "6 hours", "24 hours", "3 days", "7 days", "30 days", "Since Windows was installed" };
        public static readonly int[] Intervals = { 1000, 2000, 5000, 10000 };
        public static readonly string[] IntervalNames = { "1 s", "2 s", "5 s", "10 s" };
        public static readonly int[] StuckChoices = { 5, 15, 30, 60 };
        public static readonly string[] StuckNames = { "5 min", "15 min", "30 min", "60 min" };

        // 0 means everything since Windows was installed.
        public static int Hours
        {
            get { return Prefs.GetInt("Hours", 24, 0, 24 * 30); }
            set { Prefs.Set("Hours", value.ToString(System.Globalization.CultureInfo.InvariantCulture)); }
        }

        public static int PollMs
        {
            get { return Prefs.GetInt("PollMs", 2000, 1000, 10000); }
        }

        public static int StuckMinutes
        {
            get { return Prefs.GetInt("StuckMinutes", 15, 5, 60); }
        }

        public static bool UseWmi
        {
            get { return Prefs.GetBool("UseWmi", true); }
        }

        public static bool UseEvents
        {
            get { return Prefs.GetBool("UseEvents", true); }
        }

        public static bool WatchOnStart
        {
            get { return Prefs.GetBool("WatchOnStart", true); }
        }

        public static string HoursText(int h)
        {
            if (h <= 0) return "everything since Windows was installed";
            if (h < 24) return "the last " + h + " hours";
            if (h == 24) return "the last 24 hours";
            return "the last " + (h / 24) + " days";
        }

        public static Engine NewLive()
        {
            return Engine.ForLive(Hours, UseWmi, UseEvents, PollMs);
        }

        static int Index(int[] list, int value, int fallback)
        {
            int i = Array.IndexOf(list, value);
            return i < 0 ? fallback : i;
        }

        public static int HistoryIndex { get { return Index(Histories, Hours, 1); } }
        public static int IntervalIndex { get { return Index(Intervals, PollMs, 1); } }
        public static int StuckIndex { get { return Index(StuckChoices, StuckMinutes, 1); } }
    }

    public sealed class AboutDialog : PageForm
    {
        public static readonly string[][] CommandLine =
        {
            new string[] { "TrackVice.exe", "Watch this device" },
            new string[] { "TrackVice.exe <session.json>", "Open a saved session" },
            new string[] { "TrackVice.exe <folder>", "Read a folder of logs, such as a CCM Logs folder or a collected bundle" },
            new string[] { "/report <file.html>", "Save an HTML report of this device and exit" },
            new string[] { "/csv <file.csv>", "Save every event as CSV and exit" },
            new string[] { "/session <file.json>", "Save the session as JSON and exit" },
            new string[] { "/title <text>", "With /report or /fleet-report: the title at the top of the report" },
            new string[] { "/fleet-report <file.html> /upload <location>", "Save an HTML report over every enrollment the agents uploaded there and exit. It covers the uploads of the last /hours (default 24, 0 for all)" },
            new string[] { "/export-data <folder> /upload <location>", "Save every enrollment the agents uploaded there as CSV tables for Power BI: Enrollments, Items and Findings, with a README. It covers the uploads of the last /hours (default 24, 0 for all)" },
            new string[] { "/side intune|sccm|both", "With /fleet-report or /export-data: only the enrollments of Intune, of SCCM task sequences, or both (default). A task sequence followed by Autopilot counts for both" },
            new string[] { "/folder <path>", "With /report, /csv or /session: read a folder of logs instead of this device" },
            new string[] { "/ship-report <file.html> [/from <session.json>]", "Save a one-page ready to ship report of this device, or of a saved session, checked against the reference of the customer in use, and exit. Exits with 2 when the device is not ready" },
            new string[] { "/hours <n>", "Hours of history to read (default 24, 0 for everything since Windows was installed)" },
            new string[] { "/agent-install /customer <code>", "Install the agent with the customer code from Customers > Set up a customer: where to upload, where to get new versions, alerts and the settings" },
            new string[] { "/agent-install /upload <location>", "Install the agent: it uploads this device's session while it deploys. The location is a storage container SAS link or a folder" },
            new string[] { "/agent-remove", "Remove the agent" },
            new string[] { "/agent-check", "As administrator on a device with the agent: check its folder and registry permissions, its task, its exe against the signed version, its links and its last upload. Changes nothing. Exits with 1 when a check fails" },
            new string[] { "/agent-start /upload <location>", "In a task sequence: start the agent in the background and return at once. It ends with the task sequence. /id <id> keeps one session across restarts" },
            new string[] { "/customer-file <name>", "With /agent-install or /agent-start: the customer code from the file <name> next to TrackVice.exe, so it is not in the command line and smsts.log" },
            new string[] { "/agent-stop", "Make the last upload and stop the agent started with /agent-start" },
            new string[] { "/agent /upload <location>", "Run the agent here without installing it. /once uploads one time and exits" },
            new string[] { "/keep <hours>", "With /agent-install: how many hours the agent stays after the deployment is done. With /agent-start: how long it runs at most (default 48)" },
            new string[] { "/max-days <n>", "With /agent-install: the agent removes itself this many days after it was installed, also when the deployment is not done (default 30)" },
            new string[] { "/alert <link>", "With /agent, /agent-install or /agent-start: send failures and the end of a deployment to a Teams workflow or other webhook" },
            new string[] { "/agent /alert <link> /alert-test", "Send one test alert and exit" },
            new string[] { "/update-key <key> /update <location>", "With /agent-install: the agent installs newer versions it finds there, signed with this key. The location is a SAS link with Read, or a folder" },
            new string[] { "/publish-agent /to <location> [/exe <path>]", "Upload TrackVice.exe, or the given exe, with a signed agent/latest.json for the agents to update to. The location needs Create and Write" },
            new string[] { "/auto-timezone", "With /agent-install: turn on automatic time zone (the tzautoupdate service and location) and sync the clock. The customer code has its own setting for it" },
            new string[] { "/no-mask", "With /agent, /agent-install or /agent-start: upload passwords, keys and tokens as they are, without hiding them" },
            new string[] { "/raw-logs", "With /agent, /agent-install or /agent-start: upload the log files in the log zip as they are on the device. The session and the alerts stay masked" },
            new string[] { "/no-mdm-pack", "With /agent-install: send no MDM pack (the MDM event logs, and a PolicyVice snapshot where there is one) when MDM errors appear, and leave them out of Collect diagnostics" },
            new string[] { "/policyvice-download", "With /agent-install: on a device without PolicyVice, the agent may download PolicyVice.exe from its GitHub release for the snapshot in the MDM pack. Without it the agent asks GitHub for nothing" },
            new string[] { "--wall [/upload <location>]", "Start in the wall view: every device with the agent on one screen. Without /upload it uses the upload location of the current customer" },
            new string[] { "--layout new|classic", "Start in the new layout or the classic one, for this run only. A policy still wins" },
            new string[] { "--demo", "Play a sample Autopilot deployment" },
            new string[] { "--demo osd", "Play a sample SCCM task sequence" },
        };

        public const string CommandLinePart = "commandline", ShortcutsPart = "shortcuts";

        // The window shows the new layout: the shortcuts list its keys too. Set by MainForm when the layout changes.
        public static bool LayoutKeys;

        public AboutDialog(Theme t) : this(t, null)
        {
        }

        // Help has three pages: About, Command line and Keyboard shortcuts.
        public AboutDialog(Theme t, string part) : base(part == CommandLinePart ? "Command line" : part == ShortcutsPart ? "Keyboard shortcuts" : "About TrackVice", t)
        {
            KeyTable cli = null;
            if (part == CommandLinePart)
            {
                Add(new SectionTitle("Command line"));
                cli = new KeyTable(true, CommandLine);
                Add(cli);
                Add(new SettingRow(Glyphs.Info, "Exit codes", "0 when done, 1 on an error, and 2 when /report, /csv, /session or /fleet-report found failed items. Use Start-Process with -Wait in PowerShell.", null));
            }
            else if (part == ShortcutsPart)
            {
                Add(new SectionTitle("Keyboard shortcuts"));
                List<string[]> keys = new List<string[]>();
                keys.AddRange(new string[][] {
                    new string[] { "F5", "Read everything again" },
                    new string[] { "Ctrl+W", "Start or pause watching" },
                    new string[] { "Ctrl+F", "Search" },
                    new string[] { "Ctrl+Tab", "Next view: Progress, Timeline, Gantt, Findings, Session. Ctrl+Shift+Tab goes back" },
                    new string[] { "Ctrl+S", "Save the session" },
                    new string[] { "Ctrl+O", "Open a session or a log folder" },
                    new string[] { "Ctrl+E", "Export an HTML report" },
                    new string[] { "Ctrl+L", "Open the selected item's log in LogVice" },
                    new string[] { "Ctrl+M", "Compact view" },
                    new string[] { "Ctrl+D", LayoutKeys ? "The Devices page: the devices of every source for the time range" : "Other devices: Autopilot in Intune, devices with the agent, task sequences in SCCM" },
                    new string[] { "Ctrl+,", "Settings. Ctrl+F there searches the settings" } });
                // The keys of the new layout are listed only there; the classic list stays as it was.
                if (LayoutKeys)
                {
                    keys.Add(new string[] { Features.Mobile ? "Ctrl+1 to Ctrl+7" : "Ctrl+1 to Ctrl+6", Features.Mobile ? "Overview, Watch, Devices, Customers, Reports, Settings, Mobile" : "Overview, Watch, Devices, Customers, Reports, Settings" });
                    keys.Add(new string[] { "Ctrl+B", "Fold or unfold the sidebar" });
                }
                keys.Add(new string[] { "Ctrl+C", "Copy the selected row" });
                keys.Add(new string[] { "F1", "About TrackVice" });
                keys.Add(new string[] { "Esc", "Clear the search, or close a page" });
                Add(new KeyTable(false, keys.ToArray()));
            }
            else
            {
                AboutHero hero = new AboutHero();
                hero.Version = "Version " + Program.Version;
                hero.Detail = "Built " + Program.BuildDate;
                hero.Developer = Program.Developer;
                hero.Blurb = "Follows a deployment on a Windows device as it happens: SCCM task sequences, applications, packages and updates, Windows Autopilot with the Enrollment Status Page, and Intune apps, on one timeline with the log line behind every step. It also follows other devices: Autopilot deployments as Intune reports them, task sequences from the status messages they send to an SCCM site, and devices that run the TrackVice agent, with statistics and comparisons over their enrollments. A companion to LogVice and PolicyVice.";
                hero.License = "Free to use under the Vice Tools License.";
                Add(hero);
                Add(new SectionTitle("Privacy"));
                Add(new SettingRow(Glyphs.Shield, "TrackVice only reads", "It reads logs, the registry, WMI and event logs, and writes nothing to the device except its own settings in " + Prefs.Location + " and the files you save. It never starts, retries or cancels a deployment.", null));
                Add(new SettingRow(Glyphs.Info, "Command line and keyboard shortcuts", "They are in the Help menu.", null));
            }
            if (part == ShortcutsPart) return;

            FlatButton bCopy = new FlatButton("Copy details", Glyphs.Copy);
            bCopy.Dock = DockStyle.Left;
            bCopy.ApplyTheme(t);
            bCopy.Click += Safe.Wrap(delegate
            {
                StringBuilder b = new StringBuilder();
                b.Append("TrackVice ").Append(Program.Version).Append(" (built ").Append(Program.BuildDate).Append(") by ").Append(Program.Developer).Append("\r\n");
                b.Append("Windows: ").Append(Program.OsVersion()).Append("\r\n");
                b.Append(".NET: ").Append(Environment.Version).Append(Environment.Is64BitProcess ? ", 64-bit" : ", 32-bit").Append("\r\n");
                b.Append("Administrator: ").Append(Program.IsAdmin ? "yes" : "no").Append("\r\n");
                b.Append("Program: ").Append(ShownPath.Of(Program.Location)).Append("\r\n");
                if (cli != null) b.Append("\r\n").Append(cli.AsText());
                bCopy.Text = Menus.Copy(b.ToString()) ? "Copied" : "Clipboard busy";
            });
            footer.Controls.Add(bCopy);
        }
    }
}
