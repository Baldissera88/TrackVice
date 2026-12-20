// The version chip and the update bar of the Vice tools, drawn. This file is the same in every Vice tool, as
// src/VersionCard.cs is. It uses only WinForms and the model, not the controls or the theme of a tool: the adapter gives
// the colours, the font and the scale, places the chip after the title of the page and the bar under the title area.
namespace Vice.Shared
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Drawing.Drawing2D;
    using System.Windows.Forms;

    // Runs the model in a window: the check at once when the window is shown, a look every minute whether 6 hours have
    // passed, and the answers of the host back on the UI thread.
    public sealed class VersionCardDriver : IDisposable
    {
        public readonly VersionCardModel Model;
        Timer timer;

        public VersionCardDriver(IVersionHost host, Control owner)
        {
            Model = new VersionCardModel(host);
            Model.Post = delegate (Action a)
            {
                try
                {
                    if (owner == null || owner.IsDisposed || !owner.IsHandleCreated) return;
                    owner.BeginInvoke((MethodInvoker)delegate { a(); });
                }
                catch (InvalidOperationException) { }
            };
        }

        // Call when the window is shown. Checks at once, then every 6 hours while the window is open.
        public void Open()
        {
            Model.Opened();
            if (timer != null) return;
            timer = new Timer();
            timer.Interval = 60 * 1000;
            timer.Tick += delegate
            {
                try { Model.Tick(); }
                catch (Exception) { }
            };
            timer.Start();
        }

        public void Dispose()
        {
            if (timer == null) return;
            timer.Stop();
            timer.Dispose();
            timer = null;
        }
    }

    // Shared by the chip and the bar: colours, scale and rounded shapes.
    static class CardDraw
    {
        public static Color C(int argb) { return Color.FromArgb(argb); }

        public static Color Mix(Color over, Color under, int alpha)
        {
            int a = Math.Max(0, Math.Min(255, alpha));
            return Color.FromArgb((over.R * a + under.R * (255 - a)) / 255, (over.G * a + under.G * (255 - a)) / 255, (over.B * a + under.B * (255 - a)) / 255);
        }

        public static GraphicsPath Round(Rectangle r, int radius)
        {
            GraphicsPath p = new GraphicsPath();
            int dd = Math.Max(1, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
            p.AddArc(r.X, r.Y, dd, dd, 180, 90);
            p.AddArc(r.Right - dd, r.Y, dd, dd, 270, 90);
            p.AddArc(r.Right - dd, r.Bottom - dd, dd, dd, 0, 90);
            p.AddArc(r.X, r.Bottom - dd, dd, dd, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    // The chip after the title of the page: a rounded pill with a small dot and the version, "\u25CF 3.1.1". Green dot: up to
    // date. Grey: the check could not be made. Pulsing: checking. No dot: the check is off or not made here. The accent
    // when a newer release is ready. The tooltip has the full line; a click or Enter or Space raises Activated (the tool
    // opens its update settings).
    public sealed class VersionChip : Control
    {
        readonly VersionCardModel model;
        readonly ToolTip tip = new ToolTip();
        VersionCardView view;
        Font bold;
        Timer pulse;
        int phase;
        bool hover, down;
        // The scale of the tool (1 at 96 DPI). Set by the adapter.
        public float UiScale = 1f;
        // False in a picture: the dot of a check in progress then stands still.
        public bool Animate = true;

        public VersionChip(VersionCardModel model)
        {
            if (model == null) throw new ArgumentNullException("model");
            this.model = model;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.PushButton;
            model.Changed += OnModel;
            Take();
        }

        public VersionCardModel Model { get { return model; } }
        public VersionCardView Shown { get { return view; } }

        // Raised for a click, Enter or Space.
        public event EventHandler Activated;
        // Raised after the text changed, so the page can place the chip and what follows again.
        public event EventHandler Relayout;

        int S(float v) { return (int)Math.Round(v * UiScale); }

        // Enter and Space press the chip.
        public static bool IsActivationKey(Keys keyData)
        {
            Keys k = keyData & Keys.KeyCode;
            return (keyData & (Keys.Control | Keys.Alt)) == 0 && (k == Keys.Enter || k == Keys.Space);
        }

        void Take()
        {
            view = model.View();
            AccessibleName = view.ChipName;
            tip.SetToolTip(this, view.ChipTip);
        }

        void OnModel()
        {
            if (IsDisposed) return;
            Size before = Size;
            Take();
            Pulsing(view.Dot == ChipDot.Checking);
            if (Relayout != null && Measure() != before) Relayout(this, EventArgs.Empty);
            Invalidate();
        }

        void Pulsing(bool on)
        {
            on = on && Animate && IsHandleCreated;
            if (on && pulse == null)
            {
                pulse = new Timer();
                pulse.Interval = 80;
                pulse.Tick += delegate { phase = (phase + 1) % 20; Invalidate(); };
                pulse.Start();
            }
            else if (!on && pulse != null)
            {
                pulse.Stop();
                pulse.Dispose();
                pulse = null;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Pulsing(view.Dot == ChipDot.Checking);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                model.Changed -= OnModel;
                Pulsing(false);
                tip.Dispose();
                if (bold != null) { bold.Dispose(); bold = null; }
            }
            base.Dispose(disposing);
        }

        protected override void OnFontChanged(EventArgs e)
        {
            if (bold != null) { bold.Dispose(); bold = null; }
            base.OnFontChanged(e);
        }

        Font TextFont
        {
            get
            {
                if (!view.ChipNews) return Font;
                if (bold == null) bold = new Font(Font, FontStyle.Bold);
                return bold;
            }
        }

        bool HasDot { get { return view.Dot != ChipDot.None; } }
        int DotSize { get { return S(8); } }

        // The size the chip wants.
        public Size Measure()
        {
            int tw = TextRenderer.MeasureText(view.ChipText, TextFont, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width;
            int w = S(10) + (HasDot ? DotSize + S(6) : 0) + tw + S(10);
            int h = Math.Max(S(22), Font.Height + S(6));
            return new Size(w, h);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            VersionCardColors c = model.Host.Colors ?? new VersionCardColors();
            Color back = CardDraw.C(c.Back), card = CardDraw.C(c.Card), line = CardDraw.C(c.Line), accent = CardDraw.C(c.Accent);
            g.Clear(back);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle box = new Rectangle(0, 0, Width - 1, Height - 1);
            bool news = view.ChipNews;
            Color fill = news ? CardDraw.Mix(accent, back, 34) : (hover || down ? CardDraw.C(c.Hover) : card);
            if (news && (hover || down)) fill = CardDraw.Mix(accent, back, 56);
            Color edge = news ? CardDraw.Mix(accent, back, 140) : line;
            using (GraphicsPath p = CardDraw.Round(box, box.Height / 2))
            {
                using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, p);
                using (Pen pen = new Pen(edge)) g.DrawPath(pen, p);
            }
            int x = S(10);
            if (HasDot)
            {
                int d = DotSize;
                Rectangle dr = new Rectangle(x, (Height - d) / 2, d, d);
                Color dc;
                switch (view.Dot)
                {
                    case ChipDot.Ok: dc = CardDraw.C(c.Ok); break;
                    case ChipDot.News: dc = accent; break;
                    case ChipDot.Checking: dc = news ? accent : CardDraw.C(c.Text2); break;
                    default: dc = CardDraw.Mix(CardDraw.C(c.Text2), fill, 190); break;
                }
                if (view.Dot == ChipDot.Checking)
                {
                    // A ring that stays, and a dot inside it that fades in and out. Standing still in a picture: half.
                    int t = Animate ? phase : 7;
                    double k = 0.5 + 0.5 * Math.Sin(t / 20.0 * 2 * Math.PI);
                    using (Pen pen = new Pen(dc, Math.Max(1f, UiScale * 1.25f))) g.DrawEllipse(pen, dr);
                    Rectangle ir = Rectangle.Inflate(dr, -S(2), -S(2));
                    using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(60 + 195 * k), dc))) g.FillEllipse(b, ir);
                }
                else using (SolidBrush b = new SolidBrush(dc)) g.FillEllipse(b, dr);
                x += d + S(6);
            }
            Color text = news ? accent : CardDraw.C(c.Text2);
            // The text sits on the middle of the pill: the pill is as high as the line, plus the padding, so a centred line is right.
            TextRenderer.DrawText(g, view.ChipText, TextFont, new Rectangle(x, 0, Math.Max(0, Width - x - S(6)), Height), text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            if (Focused && ShowFocusCues)
            {
                using (GraphicsPath p = CardDraw.Round(Rectangle.Inflate(box, -1, -1), Math.Max(1, (box.Height - 2) / 2)))
                using (Pen pen = new Pen(accent, Math.Max(1f, UiScale * 1.5f))) g.DrawPath(pen, p);
            }
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; down = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { down = true; Invalidate(); } }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); down = false; Invalidate(); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button == MouseButtons.Left) Raise();
        }

        void Raise()
        {
            try { if (Activated != null) Activated(this, EventArgs.Empty); }
            catch (Exception) { }
        }

        protected override bool IsInputKey(Keys keyData)
        {
            return IsActivationKey(keyData) || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (IsActivationKey(e.KeyData)) { Raise(); e.Handled = true; e.SuppressKeyPress = true; }
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    }

    // The slim bar under the title area, shown only when a newer release is ready and its X was not pressed for that
    // version: "LogVice 3.3.0 is ready", What's new, Update and the X (Not now). One line, the colour of the accent, softly.
    public sealed class VersionBar : Control
    {
        readonly VersionCardModel model;
        readonly ToolTip tip = new ToolTip();
        readonly List<Rectangle> hits = new List<Rectangle>();
        VersionCardAction[] actions = new VersionCardAction[0];
        VersionCardView view;
        Font bold;
        int hover = -1, focus = -1;
        bool wanted;
        string tipText = "";
        // The scale of the tool (1 at 96 DPI). Set by the adapter.
        public float UiScale = 1f;

        public VersionBar(VersionCardModel model)
        {
            if (model == null) throw new ArgumentNullException("model");
            this.model = model;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            AccessibleRole = AccessibleRole.Grouping;
            model.Changed += OnModel;
            Take();
            Visible = wanted;
        }

        public VersionCardModel Model { get { return model; } }
        public VersionCardView Shown { get { return view; } }

        // True when the bar has something to say. The page gives it room only then.
        public bool Wanted { get { return wanted; } }

        // Raised when Wanted changed or the text did, so the page can lay itself out again.
        public event EventHandler Relayout;

        int S(float v) { return (int)Math.Round(v * UiScale); }

        void Take()
        {
            view = model.View();
            wanted = view.BarVisible;
            actions = view.BarActions;
            if (focus >= actions.Length) focus = actions.Length - 1;
            AccessibleName = view.BarText;
            string[] names = new string[actions.Length];
            for (int k = 0; k < actions.Length; k++) names[k] = VersionCardView.Label(actions[k]);
            AccessibleDescription = actions.Length > 0 ? "Buttons: " + string.Join(", ", names) : "";
        }

        void OnModel()
        {
            if (IsDisposed) return;
            bool before = wanted;
            Take();
            Visible = wanted;
            if (Relayout != null && (before != wanted || wanted)) Relayout(this, EventArgs.Empty);
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                model.Changed -= OnModel;
                tip.Dispose();
                if (bold != null) { bold.Dispose(); bold = null; }
            }
            base.Dispose(disposing);
        }

        protected override void OnFontChanged(EventArgs e)
        {
            if (bold != null) { bold.Dispose(); bold = null; }
            base.OnFontChanged(e);
        }

        Font Bold
        {
            get
            {
                if (bold == null) bold = new Font(Font, FontStyle.Bold);
                return bold;
            }
        }

        // The height of the bar for a page this wide: one line, or 0 when there is nothing to say.
        public int Measure(int width)
        {
            return wanted ? Math.Max(S(34), Font.Height + S(14)) : 0;
        }

        int ButtonH { get { return Math.Max(S(24), Font.Height + S(6)); } }

        int ButtonWidth(VersionCardAction a)
        {
            if (a == VersionCardAction.Dismiss) return ButtonH;
            return TextRenderer.MeasureText(VersionCardView.Label(a), Bold).Width + S(22);
        }

        // The next focus when a key is pressed on the bar: Left and Right move between the buttons and stop at the ends.
        public static int NextFocus(int focus, int count, Keys keyData)
        {
            if (count <= 0) return -1;
            Keys k = keyData & Keys.KeyCode;
            if (k == Keys.Right) return Math.Min(count - 1, focus + 1);
            if (k == Keys.Left) return Math.Max(0, focus < 0 ? 0 : focus - 1);
            return focus;
        }

        // Enter and Space press the button that has the focus.
        public static bool IsPressKey(Keys keyData)
        {
            return VersionChip.IsActivationKey(keyData);
        }

        bool CanPress(VersionCardAction a)
        {
            return a == VersionCardAction.Dismiss || !view.Busy;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            VersionCardColors c = model.Host.Colors ?? new VersionCardColors();
            Color back = CardDraw.C(c.Back), accent = CardDraw.C(c.Accent);
            g.Clear(back);
            if (!wanted) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle box = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath p = CardDraw.Round(box, S(8)))
            {
                using (SolidBrush b = new SolidBrush(CardDraw.Mix(accent, back, 30))) g.FillPath(b, p);
                using (Pen pen = new Pen(CardDraw.Mix(accent, back, 110))) g.DrawPath(pen, p);
            }
            hits.Clear();
            int bh = ButtonH, by = (Height - bh) / 2, pad = S(8);
            int right = Width - pad;
            Rectangle[] rects = new Rectangle[actions.Length];
            for (int k = actions.Length - 1; k >= 0; k--)
            {
                int w = ButtonWidth(actions[k]);
                rects[k] = new Rectangle(right - w, by, w, bh);
                right -= w + S(6);
            }
            for (int k = 0; k < actions.Length; k++) hits.Add(rects[k]);

            int x = S(14), d = S(8);
            Color dot = view.Busy ? CardDraw.Mix(accent, back, 140) : accent;
            using (SolidBrush b = new SolidBrush(dot)) g.FillEllipse(b, new Rectangle(x, (Height - d) / 2, d, d));
            int tx = x + d + S(10);
            Rectangle tr = new Rectangle(tx, 0, Math.Max(0, right - tx), Height);
            TextRenderer.DrawText(g, view.BarText, Bold, tr, CardDraw.C(c.Text), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

            for (int k = 0; k < actions.Length; k++)
            {
                Rectangle r = rects[k];
                VersionCardAction a = actions[k];
                bool enabled = CanPress(a);
                if (a == VersionCardAction.Dismiss)
                {
                    if (k == hover) using (SolidBrush b = new SolidBrush(CardDraw.Mix(accent, back, 50))) g.FillEllipse(b, r);
                    int m = r.Width / 3;
                    using (Pen pen = new Pen(CardDraw.C(c.Text2), Math.Max(1f, UiScale * 1.4f)))
                    {
                        g.DrawLine(pen, r.X + m, r.Y + m, r.Right - m - 1, r.Bottom - m - 1);
                        g.DrawLine(pen, r.Right - m - 1, r.Y + m, r.X + m, r.Bottom - m - 1);
                    }
                }
                else
                {
                    bool primary = a == VersionCardAction.Update;
                    Color fill = primary ? (k == hover && enabled ? CardDraw.Mix(CardDraw.C(c.OnAccent), accent, 36) : accent) : (k == hover && enabled ? CardDraw.Mix(accent, back, 50) : Color.Transparent);
                    if (!primary && !enabled) fill = Color.Transparent;
                    Color text = primary ? CardDraw.C(c.OnAccent) : enabled ? CardDraw.C(c.Text) : CardDraw.C(c.Text2);
                    if (primary && !enabled) fill = CardDraw.Mix(accent, back, 120);
                    using (GraphicsPath p = CardDraw.Round(r, S(6)))
                    {
                        if (fill != Color.Transparent) using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, p);
                        if (!primary) using (Pen pen = new Pen(CardDraw.Mix(accent, back, 120))) g.DrawPath(pen, p);
                    }
                    TextRenderer.DrawText(g, VersionCardView.Label(a), Bold, r, text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                }
                if (Focused && ShowFocusCues && k == focus)
                {
                    Rectangle fr = Rectangle.Inflate(r, S(2), S(2));
                    using (GraphicsPath p = CardDraw.Round(fr, a == VersionCardAction.Dismiss ? fr.Width / 2 : S(8)))
                    using (Pen pen = new Pen(accent, Math.Max(1f, UiScale * 1.5f))) g.DrawPath(pen, p);
                }
            }
        }

        int HitAt(Point pt)
        {
            for (int k = 0; k < hits.Count && k < actions.Length; k++) if (hits[k].Contains(pt)) return k;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int k = HitAt(e.Location);
            Cursor = k >= 0 && CanPress(actions[k]) ? Cursors.Hand : Cursors.Default;
            string t = k >= 0 && actions[k] == VersionCardAction.Dismiss ? "Not now" : "";
            if (t != tipText) { tipText = t; tip.SetToolTip(this, t); }
            if (k != hover) { hover = k; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hover != -1) { hover = -1; Invalidate(); }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            int k = HitAt(e.Location);
            if (k >= 0) Press(k);
        }

        void Press(int k)
        {
            if (k < 0 || k >= actions.Length || !CanPress(actions[k])) return;
            VersionCardAction a = actions[k];
            try { model.Press(a); }
            catch (Exception) { }
        }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys k = keyData & Keys.KeyCode;
            if (k == Keys.Left || k == Keys.Right) return true;
            return IsPressKey(keyData) || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (actions.Length == 0) return;
            Keys k = e.KeyCode;
            if (k == Keys.Right || k == Keys.Left) { focus = NextFocus(focus, actions.Length, e.KeyData); Invalidate(); e.Handled = true; }
            else if (IsPressKey(e.KeyData)) { Press(focus < 0 ? 0 : focus); e.Handled = true; e.SuppressKeyPress = true; }
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            if (focus < 0) focus = 0;
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            Invalidate();
        }
    }
}
