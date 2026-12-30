namespace TrackVice
{
    using System;
    using System.Drawing;
    using System.Drawing.Drawing2D;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Windows.Forms;

    // A small window that stays on top: the phase, what is installing now, overall progress and counts.
    public sealed class CompactView : Form
    {
        readonly CompactPanel panel = new CompactPanel();
        Theme theme;
        public event EventHandler FullView;

        public CompactView(Theme t)
        {
            theme = t;
            Text = "TrackVice";
            Icon = Program.AppIcon();
            Font = Fonts.Ui;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            ShowInTaskbar = true;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            ClientSize = new Size(Dpi.S(460), Dpi.S(212));
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.Right - Width - Dpi.S(24), wa.Bottom - Height - Dpi.S(24));
            panel.Dock = DockStyle.Fill;
            panel.DoubleClick += delegate { if (FullView != null) FullView(this, EventArgs.Empty); };
            Controls.Add(panel);
            Retheme(t);
            Draw.Follow(this, delegate { return theme; });
            KeyPreview = true;
        }

        readonly OfflineBar offline = new OfflineBar();
        OfflineBinding offlineBinding;
        bool offlineShown;

        // The line for a lost connection, above the rest. The window grows by its height while it shows, so the ring and
        // the texts keep their room. Only the line is new here: the window still shows the last data read.
        public void ShowConnection(ReadStatus s, Action retry)
        {
            if (IsDisposed) return;
            if (offlineBinding == null)
            {
                Controls.Add(offline);
                offlineBinding = new OfflineBinding(this, offline, "compact", retry);
                FormClosed += delegate { offlineBinding.Dispose(); };
                offline.ApplyTheme(theme);
            }
            offlineBinding.Follow(s);
            if (offline.Visible != offlineShown)
            {
                ClientSize = new Size(ClientSize.Width, ClientSize.Height + (offline.Visible ? offline.Height : -offline.Height));
                offlineShown = offline.Visible;
            }
        }

        public void Retheme(Theme t)
        {
            theme = t;
            BackColor = t.Bg;
            offline.ApplyTheme(t);
            panel.ApplyTheme(t);
            Draw.Restyle(this, t);
        }

        // What items took on other devices, for the overall percentage. Null: the defaults by kind.
        public ExpectedTimes Expected;

        public void UpdateFrom(Engine e, bool watching)
        {
            panel.Expected = Expected;
            panel.Set(e, watching);
            Session s = e.S;
            string far = panel.Known ? DevicePercent.Whole(panel.Overall).ToString(CultureInfo.InvariantCulture) + " %" : DevicePercent.StepText(s, e.Now);
            Text = (far.Length > 0 ? far + " · " : "") + s.Computer;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape || keyData == (Keys.Control | Keys.M)) { Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    sealed class CompactPanel : FlatControl
    {
        public double Overall;
        // False for a task sequence of which only the started steps are known: no percent.
        public bool Known = true;
        public ExpectedTimes Expected;
        string[] left = new string[0];
        string device = "", kind = "", phase = "", itemName = "", stateText = "", counts = "", last = "", elapsed = "";
        State itemState = State.Unknown, overallState = State.Unknown;
        int? percent;
        float spin, ring;
        bool ringSet;
        readonly List<StripSeg> strip = new List<StripSeg>();
        readonly Timer anim = new Timer();

        public CompactPanel()
        {
            anim.Interval = 50;
            anim.Tick += delegate
            {
                spin = (spin + 14) % 360;
                if (States.IsActive(itemState)) Invalidate();
            };
            anim.Start();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { anim.Dispose(); Motion.Cancel(this); }
            base.Dispose(disposing);
        }

        public void Set(Engine e, bool watching)
        {
            Session s = e.S;
            DateTime now = e.Now;
            device = s.Computer;
            kind = s.Items.Count > 0 ? s.Kind : (watching ? "Watching" : "Paused");
            Known = DevicePercent.Known(s, Expected);
            Overall = Known ? OverallProgress.Fraction(s, e.PercentClock, Expected) : 0;
            RingTo(Overall);
            strip.Clear();
            TsView ts = TsWatch.Of(s, now);
            foreach (Phase sp in s.OrderedPhases)
            {
                StripSeg sg = new StripSeg();
                sg.Fraction = TsCompact.Fraction(ts, sp, now);
                sg.State = sp.State;
                strip.Add(sg);
            }
            // A task sequence: the step the main window names, with its number and its time.
            TsCompactLine line = TsCompact.Of(s, ts, now);
            Item pick = line != null ? line.Item : null;
            if (pick == null) foreach (Item i in s.Items) if (States.IsActive(i.State) && (pick == null || i.StateUtc > pick.StateUtc)) pick = i;
            if (pick == null) foreach (Item i in s.Items) if (pick == null || i.LastUtc > pick.LastUtc) pick = i;
            if (pick != null)
            {
                Phase ph = s.FindPhase(pick.PhaseKey);
                phase = line != null ? line.Phase : TsCompact.PhaseLine(ts, ph, now);
                itemName = pick.DisplayName;
                itemState = line != null && line.Running && !States.IsActive(pick.State) ? State.Installing : pick.State;
                percent = pick.Percent;
                if (line != null && line.StateText != null) stateText = line.StateText;
                else
                {
                    stateText = StateLook.StateText(pick);
                    TimeSpan? d = pick.Duration(now);
                    if (d.HasValue) stateText += "  \u00b7  " + Txt.Duration(d);
                }
                last = line != null && line.Last != null ? line.Last : "";
                for (int k = pick.Events.Count - 1; k >= 0 && last.Length == 0; k--) last = Txt.Short(Clean(pick.Events[k].Text), 120);
            }
            else
            {
                phase = "";
                itemName = s.Items.Count == 0 ? "Waiting for a deployment" : "";
                itemState = State.Unknown;
                stateText = s.Items.Count == 0 ? "Nothing has started yet." : "";
                percent = null;
                last = "";
            }
            ItemCounts n = ItemCounts.Of(s);
            overallState = WatchHead.StripState(s);
            counts = n.Done + " of " + n.Total + " done  ·  " + n.Active + " running  ·  " + n.Failed + " failed  ·  " + n.Waiting + " waiting";
            // Only a task sequence: the steps as the status bar of the main window counts them, without the skipped ones.
            string steps = TsCompact.Counts(s, ts, AppPlace.Of(s, now), WatchHead.Overall(s, e.NewsStopped) == State.Failed);
            if (steps != null) counts = steps;
            DeploymentEstimate est = null;
            try { est = DeploymentEstimate.Make(s, now, AutopilotFlow.BoxedTime(s, now), Expected); }
            catch (Exception) { est = null; }
            left = est != null ? est.Variants() : !Known && WatchHead.Overall(s, e.NewsStopped) == State.Installing ? HeroText.NoTotal(null).Details : new string[0];
            // Intune has gone quiet, or a newer deployment replaced this one: no time left, but what is known.
            HeroText news = HeroText.From(e.NewsStopped ? e.News : null, s.FirstUtc, DateTime.UtcNow);
            if (news != null) { left = news.Leads; overallState = State.Unknown; }
            DateTime? f = s.FirstUtc;
            elapsed = f.HasValue ? OffTime.Elapsed(s, now) : "";
            Invalidate();
        }

        static string Clean(string t)
        {
            t = (t ?? "").Trim();
            while (t.StartsWith("[") && t.IndexOf(']') > 0 && t.IndexOf(']') < 40) t = t.Substring(t.IndexOf(']') + 1).TrimStart();
            return t.TrimStart('+', ' ');
        }

        // The ring eases to the new value when the numbers change.
        void RingTo(double target)
        {
            if (!ringSet) { ring = (float)target; ringSet = true; return; }
            Motion.Animate(ring, (float)target, 180, Motion.EaseOut, delegate (float v) { ring = v; Invalidate(); }, this);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(T.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int pad = Dpi.S(14), w = Width - pad * 2;
            TextFormatFlags ell = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter;
            // Header: mark, device, deployment kind, time since start.
            Draw.Mark(g, new RectangleF(pad, Dpi.S(10), Dpi.S(18), Dpi.S(18)));
            int ew = elapsed.Length > 0 ? Dpi.S(80) : 0;
            TextRenderer.DrawText(g, device + "  ·  " + kind, Fonts.SmallSemibold, new Rectangle(pad + Dpi.S(26), Dpi.S(8), w - Dpi.S(26) - ew, Dpi.S(22)), T.Text2, ell);
            if (ew > 0) TextRenderer.DrawText(g, elapsed, Fonts.Small, new Rectangle(Width - pad - ew, Dpi.S(8), ew, Dpi.S(22)), T.Text3, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            // The card with the ring and what runs now.
            Rectangle card = new Rectangle(pad, Dpi.S(36), w, Dpi.S(108));
            RectangleF cf = new RectangleF(card.X + 0.5f, card.Y + 0.5f, card.Width - 1f, card.Height - 1f);
            Shapes.Fill(g, cf, Dpi.S(12), T.Card);
            Shapes.Stroke(g, cf, Dpi.S(12), T.Divider, 1f);
            int rs = Dpi.S(76);
            RectangleF rr = new RectangleF(card.X + Dpi.S(14), card.Y + (card.Height - rs) / 2f, rs, rs);
            Color rc = overallState == State.Failed ? T.ErrFg : overallState == State.Succeeded ? T.OkFg : T.Accent;
            float rw = Dpi.S(7);
            RectangleF ri = new RectangleF(rr.X + rw / 2, rr.Y + rw / 2, rr.Width - rw, rr.Height - rw);
            using (Pen p = new Pen(Theme.Mix(T.Card, T.Text3, 0.28f), rw)) g.DrawEllipse(p, ri);
            float sweep = 360f * Math.Max(0f, Math.Min(1f, ring));
            if (sweep > 0.5f)
                using (Pen p = new Pen(rc, rw))
                {
                    p.StartCap = LineCap.Round;
                    p.EndCap = LineCap.Round;
                    g.DrawArc(p, ri, -90f, Math.Min(sweep, 359.5f));
                }
            string pct = Known ? DevicePercent.Whole(Overall).ToString(CultureInfo.InvariantCulture) : "\u2013";
            TextRenderer.DrawText(g, pct, Fonts.Title, Rectangle.Round(new RectangleF(rr.X, rr.Y, rr.Width, rr.Height - Dpi.S(6))), T.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            if (Known) TextRenderer.DrawText(g, "%", Fonts.Small, Rectangle.Round(new RectangleF(rr.X, rr.Y + rr.Height * 0.62f, rr.Width, Dpi.S(14))), T.Text3, TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);

            int tx = card.X + Dpi.S(14) + rs + Dpi.S(16), tw = card.Right - Dpi.S(14) - tx;
            bool bar = States.IsActive(itemState) && percent.HasValue && percent.Value > 0 && percent.Value < 100;
            int y = card.Y + (card.Height - Dpi.S(bar ? 90 : 80)) / 2;
            TextRenderer.DrawText(g, phase, Fonts.SmallSemibold, new Rectangle(tx, y, tw, Dpi.S(16)), T.Text3, ell);
            y += Dpi.S(18);
            StateLook.Icon(g, itemState, new RectangleF(tx, y + Dpi.S(3), Dpi.S(18), Dpi.S(18)), T, spin);
            TextRenderer.DrawText(g, itemName, Fonts.UiSemibold, new Rectangle(tx + Dpi.S(26), y, tw - Dpi.S(26), Dpi.S(24)), T.Text, ell);
            y += Dpi.S(26);
            TextRenderer.DrawText(g, stateText, Fonts.SmallSemibold, new Rectangle(tx, y, tw, Dpi.S(18)), StateLook.Color(itemState, T), ell);
            y += Dpi.S(20);
            if (bar)
            {
                StateLook.Bar(g, new RectangleF(tx, y + Dpi.S(2), Math.Min(Dpi.S(200), tw), Dpi.S(4)), percent.Value / 100.0, StateLook.Color(itemState, T), T.Divider);
                y += Dpi.S(10);
            }
            TextRenderer.DrawText(g, last, Fonts.Small, new Rectangle(tx, y, tw, Dpi.S(16)), T.Text3, ell);

            // Time left and the finish clock.
            int ly = card.Bottom + Dpi.S(10);
            string est = null;
            foreach (string v in left)
            {
                est = v;
                if (TextRenderer.MeasureText(v, Fonts.SmallSemibold, Size.Empty, TextFormatFlags.NoPadding).Width <= w) break;
            }
            if (est != null) TextRenderer.DrawText(g, est, Fonts.SmallSemibold, new Rectangle(pad, ly, w, Dpi.S(18)), T.Text, ell);

            // The thin phase strip: one rounded segment per phase.
            int sy = ly + Dpi.S(26), n = strip.Count;
            if (n > 0)
            {
                int gap = Dpi.S(3);
                float sw = (w - gap * (n - 1)) / (float)n;
                for (int k = 0; k < n; k++)
                {
                    RectangleF seg = new RectangleF(pad + k * (sw + gap), sy, sw, Dpi.S(5));
                    Shapes.Fill(g, seg, Dpi.S(2.5f), T.Divider);
                    float f = strip[k].Fraction;
                    Color c = strip[k].State == State.Failed ? T.ErrFg : strip[k].State == State.Succeeded ? T.OkFg : T.Accent;
                    if (f > 0.01f) Shapes.Fill(g, new RectangleF(seg.X, seg.Y, Math.Max(seg.Height, seg.Width * f), seg.Height), Dpi.S(2.5f), c);
                }
            }
            TextRenderer.DrawText(g, counts, Fonts.Small, new Rectangle(pad, sy + Dpi.S(9), w, Dpi.S(16)), T.Text3, ell);
        }
    }

    struct StripSeg
    {
        public float Fraction;
        public State State;
    }
}
