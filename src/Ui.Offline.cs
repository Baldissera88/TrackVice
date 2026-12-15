namespace TrackVice
{
    using System;
    using System.Drawing;
    using System.Windows.Forms;

    // The line that says the connection is lost and what is shown instead. Phase 0: text and a Retry button.
    public sealed class OfflineBar : FlatControl
    {
        readonly FlatButton retry = new FlatButton(OfflineText.Retry, "");
        string text = "";
        public event EventHandler RetryClicked;

        public OfflineBar()
        {
            Dock = DockStyle.Top;
            Height = Dpi.S(36);
            Visible = false;
            AccessibleName = "Connection";
            AccessibleRole = AccessibleRole.StaticText;
            retry.Compact = true;
            retry.AutoWidth();
            retry.Click += delegate
            {
                EventHandler h = RetryClicked;
                if (h != null) h(this, EventArgs.Empty);
            };
            Controls.Add(retry);
            LayoutRetry();
        }

        public string Line
        {
            get { return text; }
            set
            {
                text = value ?? "";
                AccessibleName = text.Length > 0 ? text : "Connection";
                Invalidate();
            }
        }

        public bool Trying
        {
            set
            {
                retry.Text = value ? OfflineText.Trying : OfflineText.Retry;
                retry.Enabled = !value;
                retry.AutoWidth();
                LayoutRetry();
            }
        }

        void LayoutRetry()
        {
            retry.Location = new Point(Math.Max(0, Width - retry.Width - Dpi.S(12)), (Height - retry.Height) / 2);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutRetry();
        }

        public override void ApplyTheme(Theme t)
        {
            base.ApplyTheme(t);
            retry.ApplyTheme(t);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(T.WarnBg);
            Rectangle r = new Rectangle(Dpi.S(16), 0, Math.Max(0, retry.Left - Dpi.S(24)), Height);
            TextRenderer.DrawText(e.Graphics, text, Fonts.Ui, r, T.WarnFg,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }
    }

    public sealed partial class MainForm
    {
        // Phase 0 stubs. The offline package fills them in.
        void WireOffline() { }

        void RetryAll() { }
    }
}
