// The version card of the Vice tools, drawn. This file is the same in every Vice tool, as src/VersionCard.cs is.
// It uses only WinForms and the model, not the controls or the theme of a tool: the adapter gives the colours, the
// font and the scale.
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

    // The card: the answer of the check on the first line, the installed version under it, the buttons on the right.
    // On a narrow page the buttons go under the text.
    public sealed class VersionCard : Control
    {
        readonly VersionCardModel model;
        readonly List<Rectangle> hits = new List<Rectangle>();
        VersionCardAction[] actions = new VersionCardAction[0];
        VersionCardView view;
        Font bold;
        int hover = -1, focus = -1;
        // The scale of the tool (1 at 96 DPI). Set by the adapter.
        public float UiScale = 1f;
        // The corner radius at 96 DPI.
        public int Radius = 8;

        public VersionCard(VersionCardModel model)
        {
            if (model == null) throw new ArgumentNullException("model");
            this.model = model;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            AccessibleRole = AccessibleRole.Grouping;
            model.Changed += OnModel;
            view = model.View();
            actions = view.Actions;
            AccessibleName = view.Spoken;
        }

        public VersionCardModel Model { get { return model; } }
        public VersionCardView Shown { get { return view; } }

        // Raised after the text changed, so the page can lay itself out again when the height changes.
        public event EventHandler Relayout;

        int S(float v) { return (int)Math.Round(v * UiScale); }

        void OnModel()
        {
            if (IsDisposed) return;
            int before = Height;
            view = model.View();
            actions = view.Actions;
            if (focus >= actions.Length) focus = actions.Length - 1;
            AccessibleName = view.Spoken;
            if (Relayout != null && Width > 0 && Measure(Width) != before) Relayout(this, EventArgs.Empty);
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                model.Changed -= OnModel;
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

        static Color C(int argb) { return Color.FromArgb(argb); }

        VersionCardColors Colors
        {
            get { return model.Host.Colors ?? new VersionCardColors(); }
        }

        // The width of each button.
        int[] ButtonWidths()
        {
            int[] w = new int[actions.Length];
            for (int k = 0; k < actions.Length; k++)
                w[k] = TextRenderer.MeasureText(VersionCardView.Label(actions[k]), Bold).Width + S(24);
            return w;
        }

        int ButtonsWidth(int[] w)
        {
            int sum = 0;
            for (int k = 0; k < w.Length; k++) sum += w[k] + (k > 0 ? S(8) : 0);
            return sum;
        }

        int LineH { get { return Font.Height + S(2); } }
        int ButtonH { get { return Math.Max(S(30), Font.Height + S(12)); } }

        // True when the buttons do not fit beside the text and go under it.
        bool Stacked(int width, int[] w)
        {
            int text = Math.Max(TextRenderer.MeasureText(view.Status, Bold).Width, TextRenderer.MeasureText(view.Installed, Font).Width);
            return S(16) + S(20) + text + S(24) + ButtonsWidth(w) + S(16) > width;
        }

        int TextLines { get { return 2 + (view.Detail.Length > 0 ? 1 : 0); } }

        public int Measure(int width)
        {
            int[] w = ButtonWidths();
            int text = TextLines * LineH;
            int pad = S(12);
            if (Stacked(width, w)) return pad + text + S(10) + ButtonH + pad;
            return pad + Math.Max(text, ButtonH) + pad;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            VersionCardColors c = Colors;
            g.Clear(C(c.Back));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle box = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath p = Round(box, S(Radius)))
            {
                using (SolidBrush b = new SolidBrush(C(c.Card))) g.FillPath(b, p);
                using (Pen pen = new Pen(C(c.Line))) g.DrawPath(pen, p);
            }
            int[] w = ButtonWidths();
            bool stacked = Stacked(Width, w);
            int pad = S(12), x = S(16);
            int textH = TextLines * LineH;
            int top = stacked ? pad : (Height - textH) / 2;

            // The dot: green when up to date, the accent for news, amber when the check failed, grey otherwise.
            Color dot = view.Tone == 1 ? C(c.Ok) : view.Tone == 2 ? C(c.Accent) : view.Tone == 3 ? C(c.Warn) : C(c.Text2);
            int d = S(8);
            Rectangle dr = new Rectangle(x, top + (LineH - d) / 2, d, d);
            if (view.Busy) using (Pen pen = new Pen(dot, Math.Max(1f, UiScale * 1.5f))) g.DrawEllipse(pen, dr);
            else using (SolidBrush b = new SolidBrush(dot)) g.FillEllipse(b, dr);
            int tx = x + d + S(12);
            int tw = Math.Max(S(40), (stacked ? Width - S(16) : Width - S(16) - ButtonsWidth(w) - S(16)) - tx);
            TextFormatFlags f = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(g, view.Status, Bold, new Rectangle(tx, top, tw, LineH), C(c.Text), f);
            TextRenderer.DrawText(g, view.Installed, Font, new Rectangle(tx, top + LineH, tw, LineH), C(c.Text2), f);
            if (view.Detail.Length > 0) TextRenderer.DrawText(g, view.Detail, Font, new Rectangle(tx, top + 2 * LineH, tw, LineH), C(c.Text2), f);

            hits.Clear();
            int bh = ButtonH;
            int bx = stacked ? tx : Width - S(16) - ButtonsWidth(w);
            int by = stacked ? top + textH + S(10) : (Height - bh) / 2;
            for (int k = 0; k < actions.Length; k++)
            {
                Rectangle r = new Rectangle(bx, by, w[k], bh);
                hits.Add(r);
                bool enabled = CanPress(actions[k]);
                bool primary = actions[k] == VersionCardAction.Update;
                Color fill = primary ? C(c.Accent) : k == hover && enabled ? C(c.Hover) : C(c.Card);
                Color text = primary ? C(c.OnAccent) : enabled ? C(c.Text) : C(c.Text2);
                using (GraphicsPath p = Round(r, S(6)))
                {
                    using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, p);
                    if (!primary) using (Pen pen = new Pen(C(c.Line))) g.DrawPath(pen, p);
                    if (primary && k == hover) using (SolidBrush b = new SolidBrush(Color.FromArgb(36, C(c.OnAccent)))) g.FillPath(b, p);
                }
                TextRenderer.DrawText(g, VersionCardView.Label(actions[k]), Bold, r, text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                if (Focused && k == focus)
                {
                    Rectangle fr = Rectangle.Inflate(r, S(2), S(2));
                    using (GraphicsPath p = Round(fr, S(8)))
                    using (Pen pen = new Pen(C(c.Accent), Math.Max(1f, UiScale * 1.5f))) g.DrawPath(pen, p);
                }
                bx += w[k] + S(8);
            }
        }

        bool CanPress(VersionCardAction a)
        {
            if (a == VersionCardAction.CheckNow || a == VersionCardAction.CheckAgain) return view.CheckNowEnabled;
            return !view.Busy;
        }

        static GraphicsPath Round(Rectangle r, int radius)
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
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (actions.Length == 0) return;
            if (e.KeyCode == Keys.Right) { focus = Math.Min(actions.Length - 1, focus + 1); Invalidate(); e.Handled = true; }
            else if (e.KeyCode == Keys.Left) { focus = Math.Max(0, focus - 1); Invalidate(); e.Handled = true; }
            else if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { Press(focus < 0 ? 0 : focus); e.Handled = true; }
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
