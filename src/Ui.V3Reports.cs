namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Globalization;
    using System.IO;
    using System.Text;
    using System.Threading;
    using System.Windows.Forms;

    // What the Reports page asks the window to do: the dialogs and the files.
    public sealed class ReportsActions
    {
        // Statistics, with the hours of the range.
        public Action<int> OpenStatistics;
        // The customer report, with the filter and the days of the range.
        public Action<OverviewFilter, int> CustomerReport;
        public Action<RangeReport> SaveCsv, SaveFleet;
    }

    // One bar of a chart: a day or a month.
    public sealed class BarPoint
    {
        public string Label, Tip;
        public int Done, Failed;
    }

    // A card with a title, a legend and stacked bars: done below, failed above. A tooltip says the numbers of a bar.
    public sealed class BarsCard : FlatControl
    {
        public string Title = "", Empty = "";
        public List<BarPoint> Bars = new List<BarPoint>();
        readonly ToolTip tip = new ToolTip();
        int hot = -1;
        string tipText = "";

        public BarsCard()
        {
            TabStop = false;
            AccessibleRole = AccessibleRole.Chart;
            Height = Dpi.S(250);
        }

        public void SetBars(List<BarPoint> bars)
        {
            Bars = bars ?? new List<BarPoint>();
            int done = 0, failed = 0;
            foreach (BarPoint b in Bars) { done += b.Done; failed += b.Failed; }
            AccessibleName = Title;
            AccessibleDescription = Bars.Count == 0 ? Empty : Bars.Count + " bars, " + done + " done, " + failed + " failed";
            hot = -1;
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) tip.Dispose();
            base.Dispose(disposing);
        }

        Rectangle Plot()
        {
            int top = Dpi.S(20) + Fonts.Heading.Height + Dpi.S(14);
            return new Rectangle(Dpi.S(20) + Dpi.S(34), top, Math.Max(10, Width - Dpi.S(40) - Dpi.S(34)), Math.Max(10, Height - top - Dpi.S(20) - Fonts.Small.Height - Dpi.S(6)));
        }

        static int Ceiling(List<BarPoint> bars)
        {
            int max = 1;
            foreach (BarPoint b in bars) max = Math.Max(max, b.Done + b.Failed);
            if (max <= 4) return max;
            return (int)(Math.Ceiling(max / 4.0) * 4);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Bg);
            RectangleF rf = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Shapes.Fill(g, rf, Dpi.S(12), T.Card);
            Shapes.Stroke(g, rf, Dpi.S(12), T.Divider, 1f);
            int x = Dpi.S(20);
            Draw.Text(g, Title, Fonts.Heading, new Rectangle(x, Dpi.S(18), Math.Max(10, Width - x * 2 - Dpi.S(190)), Fonts.Heading.Height + 2), T.Text, Draw.Line);
            Legend(g);
            Rectangle p = Plot();
            if (Bars.Count == 0)
            {
                Draw.Text(g, Empty, Fonts.Ui, p, T.Text3, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                return;
            }
            int top = Ceiling(Bars);
            // As many lines as there is height for, so the numbers on the axis never overlap in a low chart.
            int ticks = Math.Min(4, top);
            ticks = Math.Max(Math.Min(1, top), Math.Min(ticks, p.Height / (Fonts.Small.Height + Dpi.S(6))));
            using (Pen grid = new Pen(T.Divider))
                for (int t = 0; t <= ticks; t++)
                {
                    int v = ticks == 0 ? 0 : (int)Math.Round(top * (double)t / ticks);
                    int y = p.Bottom - (int)Math.Round(p.Height * (double)v / top);
                    g.DrawLine(grid, p.Left, y, p.Right, y);
                    Draw.Text(g, v.ToString(CultureInfo.InvariantCulture), Fonts.Small, new Rectangle(x, y - Fonts.Small.Height / 2 - 1, Dpi.S(30), Fonts.Small.Height + 2), T.Text3, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                }
            float slot = p.Width / (float)Bars.Count;
            float bw = Math.Max(2f, Math.Min(Dpi.S(34), slot * 0.72f));
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
            for (int k = 0; k < Bars.Count; k++)
            {
                BarPoint b = Bars[k];
                float bx = p.Left + slot * k + (slot - bw) / 2f;
                float hDone = p.Height * (float)b.Done / top, hFail = p.Height * (float)b.Failed / top;
                Color ok = k == hot ? Theme.Mix(T.OkFg, T.Text, 0.25f) : T.OkFg, bad = k == hot ? Theme.Mix(T.ErrFg, T.Text, 0.25f) : T.ErrFg;
                using (SolidBrush bo = new SolidBrush(ok))
                using (SolidBrush bb = new SolidBrush(bad))
                {
                    if (b.Done > 0) g.FillRectangle(bo, bx, p.Bottom - hDone, bw, Math.Max(1f, hDone));
                    if (b.Failed > 0) g.FillRectangle(bb, bx, p.Bottom - hDone - hFail, bw, Math.Max(1f, hFail));
                }
            }
            // About five labels under the bars: the first, the last and some between.
            int step = Math.Max(1, (int)Math.Ceiling(Bars.Count / 5.0));
            int lw = Dpi.S(64);
            for (int k = 0; k < Bars.Count; k += step)
            {
                if (Bars.Count - 1 - k < step && k != Bars.Count - 1 && Bars.Count > 5) continue;
                float cx = p.Left + slot * k + slot / 2f;
                Rectangle lr = new Rectangle((int)cx - lw / 2, p.Bottom + Dpi.S(6), lw, Fonts.Small.Height + 2);
                if (lr.Left < p.Left - Dpi.S(10)) lr.X = p.Left - Dpi.S(10);
                if (lr.Right > Width - Dpi.S(8)) lr.X = Width - Dpi.S(8) - lw;
                Draw.Text(g, Bars[k].Label, Fonts.Small, lr, T.Text3, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            }
        }

        void Legend(Graphics g)
        {
            int y = Dpi.S(18) + (Fonts.Heading.Height - Fonts.Small.Height) / 2;
            int x = Width - Dpi.S(20);
            string[] names = { "Failed", "Done" };
            Color[] cols = { T.ErrFg, T.OkFg };
            for (int i = 0; i < names.Length; i++)
            {
                int w = TextRenderer.MeasureText(names[i], Fonts.Small).Width;
                x -= w;
                Draw.Text(g, names[i], Fonts.Small, new Rectangle(x, y, w + 2, Fonts.Small.Height + 2), T.Text2, Draw.Line);
                x -= Dpi.S(16);
                using (SolidBrush b = new SolidBrush(cols[i])) g.FillRectangle(b, x, y + (Fonts.Small.Height - Dpi.S(10)) / 2, Dpi.S(10), Dpi.S(10));
                x -= Dpi.S(14);
            }
        }

        int At(Point pt)
        {
            Rectangle p = Plot();
            if (Bars.Count == 0 || pt.X < p.Left || pt.X >= p.Right || pt.Y < p.Top || pt.Y > p.Bottom + Dpi.S(4)) return -1;
            int k = (int)((pt.X - p.Left) / (p.Width / (float)Bars.Count));
            return k < 0 || k >= Bars.Count ? -1 : k;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int k = At(e.Location);
            if (k != hot)
            {
                hot = k;
                Invalidate();
                string text = k < 0 ? "" : Bars[k].Tip ?? "";
                if (text != tipText)
                {
                    tipText = text;
                    if (text.Length == 0) tip.Hide(this); else tip.SetToolTip(this, text);
                }
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hot = -1;
            tipText = "";
            tip.Hide(this);
            base.OnMouseLeave(e);
        }
    }

    // The Reports page of the new layout: the numbers of the time range and the customer at the top, as charts and
    // tables, and the exports. The numbers come from RangeReport; past 7 days they say when they are not complete.
    public sealed class V3ReportsPage : ShellPage
    {
        public static readonly string[] TabIds = { "overview", "customers", "profiles", "apps", "history" };
        static readonly string[] TabNames = { "Overview", "Per customer", "Per profile", "Apps that fail", "History" };
        static readonly int[] PeriodHours = { 24, 168, 720, 2160, 8760 };

        readonly ReportsActions actions;
        readonly Label title = new Label(), sub = new Label(), partial = new Label(), note = new Label();
        readonly Segmented tabs = new Segmented(TabNames);
        readonly BarsCard bars = new BarsCard();
        readonly Label sectionTitle = new Label();
        readonly Table<RangeGroup> customers = new Table<RangeGroup>();
        readonly Table<RangeGroup> profiles = new Table<RangeGroup>();
        readonly Table<FailedApp> apps = new Table<FailedApp>();
        readonly Table<MonthCount> months = new Table<MonthCount>();
        readonly Panel export = new Panel();
        readonly Label exportNote = new Label(), pdfNote = new Label(), exportTitle = new Label();
        readonly FlatButton bPdf = new FlatButton("Customer report (PDF)", null), bCsv = new FlatButton("Every deployment (CSV)", null),
            bFleet = new FlatButton("Fleet report (HTML)", null), bStats = new FlatButton("Open Statistics…", null);

        RangeReport report, yearReport;
        string yearKey = "";
        int req, yearReq;
        bool active;
        string tab = TabIds[0];
        bool demoShot;

        public V3ReportsPage(ReportsActions actions)
        {
            this.actions = actions ?? new ReportsActions();
            AccessibleName = "Reports";
            Padding = new Padding(Dpi.S(28), Dpi.S(20), Dpi.S(28), Dpi.S(20));
            title.Text = "Reports";
            title.Font = Fonts.Display;
            title.AutoSize = false;
            sub.AutoSize = false;
            sub.Font = Fonts.Ui;
            partial.AutoSize = false;
            partial.Font = Fonts.Small;
            partial.Visible = false;
            note.AutoSize = false;
            note.Font = Fonts.Small;
            sectionTitle.AutoSize = false;
            sectionTitle.Font = Fonts.Heading;
            exportTitle.Text = "Export";
            exportTitle.Font = Fonts.Heading;
            exportTitle.AutoSize = false;
            exportNote.Text = "Uses the customer and the time range at the top.";
            exportNote.Font = Fonts.Small;
            exportNote.AutoSize = false;
            pdfNote.Font = Fonts.Small;
            pdfNote.AutoSize = false;
            export.Controls.AddRange(new Control[] { exportTitle, exportNote, bPdf, pdfNote, bCsv, bFleet, bStats });
            foreach (FlatButton b in new FlatButton[] { bPdf, bCsv, bFleet, bStats }) { b.Outline = true; b.Height = Dpi.S(36); }
            bPdf.Click += Safe.Wrap(delegate { if (Ctx != null && actions != null && this.actions.CustomerReport != null) this.actions.CustomerReport(Ctx.View.Filter(DeviceSides.Both), Math.Max(1, Ctx.View.Range.Hours / 24)); });
            bCsv.Click += Safe.Wrap(delegate { if (report != null && this.actions.SaveCsv != null) this.actions.SaveCsv(report); });
            bFleet.Click += Safe.Wrap(delegate { if (report != null && this.actions.SaveFleet != null) this.actions.SaveFleet(report); });
            bStats.Click += Safe.Wrap(delegate { if (Ctx != null && this.actions.OpenStatistics != null) this.actions.OpenStatistics(Ctx.View.Range.Hours); });

            customers.Col("Customer", 200, delegate (RangeGroup g) { return string.IsNullOrEmpty(g.Name) ? "No customer" : g.Name; }).Fill = true;
            GroupColumns(customers);
            profiles.Col("Profile or task sequence", 240, delegate (RangeGroup g) { return string.IsNullOrEmpty(g.Name) ? "Not named" : g.Name; }).Fill = true;
            GroupColumns(profiles);
            apps.Col("App, script or step", 260, delegate (FailedApp a) { return a.Name; }).Fill = true;
            apps.Col("Type", 120, delegate (FailedApp a) { return a.Kind; });
            apps.Col("Failed on", 130, delegate (FailedApp a) { return a.Of > 0 ? a.Failed + " of " + a.Of + " devices" : a.Failed + (a.Failed == 1 ? " device" : " devices"); });
            apps.Col("Example", 170, delegate (FailedApp a) { return a.FailedOn; });
            apps.EmptyText = "No app, script or step failed in this range.";
            months.Col("Month", 160, delegate (MonthCount m) { return m.Month.ToString("MMMM yyyy", CultureInfo.InvariantCulture); }).Fill = true;
            months.Col("Done", 100, delegate (MonthCount m) { return m.Done.ToString(CultureInfo.InvariantCulture); }).Right = true;
            months.Col("Failed", 100, delegate (MonthCount m) { return m.Failed.ToString(CultureInfo.InvariantCulture); }).Right = true;
            months.Col("Success", 100, delegate (MonthCount m) { int n = m.Done + m.Failed; return n == 0 ? "–" : Math.Round(m.Done * 100.0 / n).ToString("0", CultureInfo.InvariantCulture) + " %"; }).Right = true;
            months.EmptyText = "No deployments in the last 12 months.";
            customers.ForeColor = profiles.ForeColor = delegate (RangeGroup g) { return g.N.Rate >= 0 && g.N.Rate < 70 && Theme != null ? Theme.ErrFg : Color.Empty; };

            tabs.Changed += Safe.Wrap(delegate { SetTab(TabIds[Math.Max(0, tabs.Selected)], true); });

            // The page that fills is added first, then what sits above it (dock order).
            Controls.Add(customers.Grid);
            Controls.Add(profiles.Grid);
            Controls.Add(apps.Grid);
            Controls.Add(months.Grid);
            Controls.AddRange(new Control[] { bars, sectionTitle, note, partial, tabs, sub, title, export });
            foreach (Control c in new Control[] { customers.Grid, profiles.Grid, apps.Grid, months.Grid }) c.Dock = DockStyle.None;
            Resize += delegate { DoLayout(); };
            ShowTab();
        }

        static void GroupColumns(Table<RangeGroup> t)
        {
            t.Col("Deployments", 110, delegate (RangeGroup g) { return g.N.Devices.ToString(CultureInfo.InvariantCulture); }).Right = true;
            t.Col("Success", 90, delegate (RangeGroup g) { return g.N.Rate < 0 ? "–" : Math.Round(g.N.Rate).ToString("0", CultureInfo.InvariantCulture) + " %"; }).Right = true;
            t.Col("Median time", 110, delegate (RangeGroup g) { return g.N.Median > 0 ? Txt.DurationShort(TimeSpan.FromSeconds(Math.Min(g.N.Median, 3650.0 * 86400))) : "–"; }).Right = true;
            t.Col("Most failed", 200, delegate (RangeGroup g) { return string.IsNullOrEmpty(g.MostFailed) ? "None" : g.MostFailed; });
            t.EmptyText = "No deployments in this range.";
        }

        public override string Id { get { return ShellPages.Reports; } }
        public override string Title { get { return "Reports"; } }
        public override bool UsesTimeRange { get { return true; } }
        public override bool UsesCustomerFilter { get { return true; } }
        public override bool UsesSnapshot { get { return true; } }

        // ---------- state ----------

        public static string TabOf(string state)
        {
            if (string.IsNullOrEmpty(state)) return TabIds[0];
            foreach (string part in state.Split(';'))
            {
                int k = part.IndexOf('=');
                if (k > 0 && part.Substring(0, k).Trim() == "tab")
                {
                    string v = part.Substring(k + 1).Trim().ToLowerInvariant();
                    if (Array.IndexOf(TabIds, v) >= 0) return v;
                }
            }
            return TabIds[0];
        }

        public override string SaveState()
        {
            return "tab=" + tab;
        }

        void SetTab(string id, bool raise)
        {
            if (Array.IndexOf(TabIds, id) < 0) id = TabIds[0];
            bool changed = id != tab;
            tab = id;
            int i = Array.IndexOf(TabIds, id);
            if (tabs.Selected != i) tabs.Selected = i;
            ShowTab();
            Render();
            if (changed && raise) RaiseStateChanged();
        }

        // ---------- the page host ----------

        public override void Activate(ShellContext ctx, string state)
        {
            base.Activate(ctx, state);
            active = true;
            if (ctx.Theme != null) ApplyTheme(ctx.Theme());
            string t = TabOf(state);
            tab = t;
            int i = Array.IndexOf(TabIds, t);
            if (tabs.Selected != i) tabs.Selected = i;
            ShowTab();
            Reload();
        }

        public override void Deactivate()
        {
            active = false;
            req++;
            yearReq++;
        }

        public override void RangeChanged(TimeRange r) { if (active) Reload(); }
        public override void CustomerChanged(string customer) { if (active) Reload(); }
        public override void SnapshotChanged() { if (active) Reload(); }

        public override void RefreshNow(bool force)
        {
            if (Ctx == null || !active) return;
            yearKey = "";
            if (Ctx.ReadSnapshot != null) Ctx.ReadSnapshot(force);
            Reload();
        }

        // Ctrl+Tab and Ctrl+PageDown go to the next tab, as in the device view. Alt+Left and Alt+Right stay Back and
        // Forward of the window.
        public override bool HandleKey(Keys keyData)
        {
            int d = ReportTabKeys.Step((int)keyData);
            if (d == 0) return false;
            int i = Math.Max(0, Math.Min(TabIds.Length - 1, tabs.Selected + d));
            if (i == tabs.Selected) return true;
            SetTab(TabIds[i], true);
            return true;
        }

        void Reload()
        {
            if (Ctx == null || Ctx.View == null) return;
            if (demoShot) { Render(); return; }
            int my = ++req;
            TimeRange range = Ctx.View.Range;
            if (Ctx.Snapshot != null && Ctx.Snapshot() == null)
            {
                report = null;
                Render();
                return;
            }
            Ctx.Report(Ctx.View.Filter(DeviceSides.Both), delegate (RangeReport r)
            {
                if (!active || my != req || r == null) return;
                if (r.Range != range && (r.Range == null || r.Range.Id != range.Id)) return;
                report = r;
                Render();
            });
        }

        // ---------- drawing the page ----------

        string SubText()
        {
            TimeRange range = Ctx != null && Ctx.View != null ? Ctx.View.Range : TimeRange.Default;
            if (report == null) return range.Label + ".";
            TimeZoneInfo tz = TimeZoneInfo.Local;
            DateTime a = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(report.FromUtc, DateTimeKind.Utc), tz), b = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(report.ToUtc, DateTimeKind.Utc), tz);
            string fmt = range.Hours >= 8760 ? "d MMM yyyy" : "d MMM";
            return range.Label + ": " + a.ToString(fmt, CultureInfo.InvariantCulture) + " to " + b.ToString(fmt, CultureInfo.InvariantCulture) + ".";
        }

        // "64 deployments, 81 % success, median 44 min" and the change against the span before.
        public static string Summary(RangeReport r)
        {
            if (r == null) return "";
            CustomerReportBatch.Numbers n = r.Now;
            if (n.Devices == 0) return "No deployments in this range.";
            StringBuilder b = new StringBuilder();
            b.Append(n.Devices.ToString(CultureInfo.InvariantCulture)).Append(n.Devices == 1 ? " deployment" : " deployments");
            if (n.Rate >= 0) b.Append(", ").Append(Math.Round(n.Rate).ToString("0", CultureInfo.InvariantCulture)).Append(" % success");
            if (n.Median > 0) b.Append(", median ").Append(Txt.DurationShort(TimeSpan.FromSeconds(Math.Min(n.Median, 3650.0 * 86400))));
            string span = r.Range.Label.StartsWith("Last ", StringComparison.Ordinal) ? r.Range.Label.Substring(5) : r.Range.Label;
            if (r.Before != null && r.Before.Rate >= 0 && n.Rate >= 0)
            {
                int d = (int)Math.Round(n.Rate - r.Before.Rate);
                if (d != 0) b.Append(". ").Append(d > 0 ? "+" : "−").Append(Math.Abs(d).ToString(CultureInfo.InvariantCulture)).Append(" pts against the ").Append(span).Append(" before");
            }
            b.Append(".");
            return b.ToString();
        }

        void Render()
        {
            if (Theme == null) return;
            TimeRange range = Ctx != null && Ctx.View != null ? Ctx.View.Range : TimeRange.Default;
            sub.Text = report == null ? "Reading deployments…" : SubText() + " " + Summary(report);
            bool loading = report == null;
            partial.Visible = report != null && report.Partial && report.PartialText != null;
            partial.Text = partial.Visible ? report.PartialText : "";
            bCsv.Enabled = report != null && report.Rows.Count > 0;
            bFleet.Enabled = report != null && report.Rows.Count > 0;
            int ci = TimeRange.Cover(range.Hours, PeriodHours);
            pdfNote.Text = "The report counts whole days: " + CustomerReportBatch.PeriodNames[ci] + ".";

            SetRows(customers, loading ? new List<RangeGroup>() : report.ByCustomer());
            SetRows(profiles, loading ? new List<RangeGroup>() : report.ByProfile());
            SetRows(apps, loading ? new List<FailedApp>() : report.FailedApps());
            if (!loading) apps.EmptyText = report.SessionRows < report.Rows.Count && report.Rows.Count > 0
                ? "No app, script or step failed on the " + report.SessionRows + " of " + report.Rows.Count + " deployments whose details were read."
                : "No app, script or step failed in this range.";
            string empty = loading ? "Reading deployments…" : "No deployments in this range.";
            bool byMonth = range.Hours / 24 > CustomerReportBatch.MaxDays;
            bars.Title = byMonth ? "Deployments per month" : "Deployments per day";
            bars.Empty = empty;
            bars.SetBars(loading ? null : (byMonth ? MonthBars(report.PerMonth(TimeZoneInfo.Local)) : DayBars(report.PerDay(TimeZoneInfo.Local))));
            sectionTitle.Text = tab == "overview" ? "Per customer" : tab == "history" ? "Month by month" : "";
            RenderHistory();
            note.Text = NoteText();
            DoLayout();
        }

        string NoteText()
        {
            if (report == null) return "";
            if (tab == "apps")
            {
                string s = "Counted over the deployments whose details were read: " + report.SessionRows + " of " + report.Rows.Count + ".";
                if (report.HistoryRows > 0) s += " " + report.HistoryRows + " more come from history records, which name the one item that failed.";
                return s;
            }
            if (tab == "history") return "Always the last 12 months, by month. The rest of the page follows the time range at the top.";
            if (tab == "customers" || tab == "profiles") return "Success is the share of finished deployments with no failed item. Rows under 70 % are marked.";
            return "";
        }

        // A report is read, not picked from: no row is selected.
        static void SetRows<R>(Table<R> t, List<R> rows) where R : class
        {
            t.SetRows(rows);
            try { t.Grid.CurrentCell = null; t.Grid.ClearSelection(); } catch (Exception) { }
        }

        static List<BarPoint> DayBars(List<DayCount> days)
        {
            List<BarPoint> l = new List<BarPoint>();
            foreach (DayCount d in days)
            {
                BarPoint b = new BarPoint();
                b.Done = d.Done;
                b.Failed = d.Failed;
                b.Label = d.Day.ToString("d MMM", CultureInfo.InvariantCulture);
                b.Tip = b.Label + ": " + d.Done + " done, " + d.Failed + " failed";
                l.Add(b);
            }
            return l;
        }

        static List<BarPoint> MonthBars(List<MonthCount> ms)
        {
            List<BarPoint> l = new List<BarPoint>();
            foreach (MonthCount m in ms)
            {
                BarPoint b = new BarPoint();
                b.Done = m.Done;
                b.Failed = m.Failed;
                b.Label = m.Month.ToString("MMM yy", CultureInfo.InvariantCulture);
                b.Tip = m.Month.ToString("MMMM yyyy", CultureInfo.InvariantCulture) + ": " + m.Done + " done, " + m.Failed + " failed";
                l.Add(b);
            }
            return l;
        }

        // The History tab shows the last 12 months whatever the range is. A range of 12 months already has them.
        void RenderHistory()
        {
            if (tab != "history") return;
            RangeReport year = null;
            if (report != null && report.Range != null && report.Range.Id == TimeRange.Year.Id) year = report;
            else if (yearReport != null && Ctx != null && yearKey == YearKey()) year = yearReport;
            if (year == null && report != null && Ctx != null && !demoShot) StartYear();
            bars.Title = "Deployments per month";
            bars.Empty = year == null ? "Reading 12 months…" : "No deployments in the last 12 months.";
            List<MonthCount> ms = year == null ? new List<MonthCount>() : year.PerMonth(TimeZoneInfo.Local);
            bars.SetBars(year == null ? null : MonthBars(ms));
            SetRows(months, ms);
            if (year != null && year.Partial && year.PartialText != null)
            {
                partial.Visible = true;
                partial.Text = year.PartialText;
            }
            else if (year == null) partial.Visible = false;
        }

        string YearKey()
        {
            OverviewSnapshot s = Ctx.Snapshot != null ? Ctx.Snapshot() : null;
            return (Ctx.View.Customer ?? "") + "|" + (s != null ? s.ReadUtc.Ticks : 0);
        }

        void StartYear()
        {
            OverviewSnapshot snap = Ctx.Snapshot != null ? Ctx.Snapshot() : null;
            if (snap == null) return;
            string key = YearKey();
            int my = ++yearReq;
            OverviewFilter f = Ctx.View.Filter(DeviceSides.Both);
            List<IOverviewSource> sources = Ctx.Sources != null ? Ctx.Sources() : null;
            DateTime now = DateTime.UtcNow;
            ThreadPool.QueueUserWorkItem(delegate
            {
                RangeReport r = null;
                try { r = RangeReport.Build(snap, sources, f, TimeRange.Year, now, true); }
                catch (Exception) { r = null; }
                if (r == null) return;
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        Safe.Run(delegate
                        {
                            if (!active || my != yearReq) return;
                            yearReport = r;
                            yearKey = key;
                            Render();
                        });
                    });
                }
                catch (Exception) { }
            });
        }

        // ---------- layout ----------

        void ShowTab()
        {
            bool overview = tab == "overview", history = tab == "history";
            bars.Visible = overview || history;
            sectionTitle.Visible = overview || history;
            customers.Grid.Visible = overview || tab == "customers";
            profiles.Grid.Visible = tab == "profiles";
            apps.Grid.Visible = tab == "apps";
            months.Grid.Visible = history;
        }

        void DoLayout()
        {
            if (Theme == null || ClientSize.Width <= 0) return;
            int x = Padding.Left, y = Padding.Top, w = ClientSize.Width - Padding.Horizontal;
            int gap = Dpi.S(16);
            bool narrow = w < Dpi.S(900);
            int exportW = Dpi.S(270);
            // Title and tabs on one row when there is room.
            int th = Fonts.Display.Height + Dpi.S(4);
            bool tabsBeside = w >= tabs.Width + Dpi.S(200) + Dpi.S(160);
            title.SetBounds(x, y, tabsBeside ? w - tabs.Width - gap : w, th);
            if (tabsBeside) { tabs.Location = new Point(x + w - tabs.Width, y + (th - tabs.Height) / 2); y += th; }
            else { y += th + Dpi.S(2); sub.SetBounds(0, 0, 0, 0); }
            int sh = TextHeight(sub.Text, Fonts.Ui, tabsBeside ? w : w) ;
            sub.SetBounds(x, y, w, sh);
            y += sh + Dpi.S(10);
            if (!tabsBeside) { tabs.Location = new Point(x, y); y += tabs.Height + Dpi.S(12); }
            else y += Dpi.S(2);
            if (partial.Visible)
            {
                int ph = TextHeight(partial.Text, Fonts.Small, w - Dpi.S(24)) + Dpi.S(12);
                partial.SetBounds(x, y, w, ph);
                y += ph + Dpi.S(12);
            }
            int bottom = ClientSize.Height - Padding.Bottom;
            // The export card: on the right, or under the page when narrow.
            LayoutExport(x, w, y, bottom, narrow, exportW, gap);
            int cw = narrow ? w : w - exportW - gap;
            int cb = narrow ? export.Top - gap : bottom;
            int cy = y;
            if (bars.Visible)
            {
                int bh = Math.Max(Dpi.S(150), Math.Min(Dpi.S(300), (int)((cb - cy) * 0.42)));
                // On the Overview tab the short table keeps its rows without a scroll bar: the chart gives way first.
                if (tab == "overview" && customers.Rows.Count > 0)
                {
                    int table = customers.Grid.ColumnHeadersHeight + customers.Rows.Count * customers.Grid.RowTemplate.Height + 2;
                    int rest = cb - cy - Dpi.S(14) - (Fonts.Heading.Height + Dpi.S(10)) - Math.Min(table, Dpi.S(200));
                    bh = Math.Max(Dpi.S(130), Math.Min(bh, rest));
                }
                bars.SetBounds(x, cy, cw, bh);
                cy += bh + Dpi.S(14);
            }
            if (sectionTitle.Visible)
            {
                sectionTitle.SetBounds(x, cy, cw, Fonts.Heading.Height + 4);
                cy += Fonts.Heading.Height + Dpi.S(10);
            }
            int nh = 0;
            if (note.Text.Length > 0)
            {
                nh = TextHeight(note.Text, Fonts.Small, cw) + Dpi.S(6);
                note.SetBounds(x, cb - nh, cw, nh);
                note.Visible = true;
            }
            else note.Visible = false;
            Rectangle area = new Rectangle(x, cy, cw, Math.Max(Dpi.S(60), cb - cy - (nh > 0 ? nh + Dpi.S(6) : 0)));
            foreach (Control c in new Control[] { customers.Grid, profiles.Grid, apps.Grid, months.Grid }) if (c.Visible) c.Bounds = area;
            // The short table of the Overview is as high as its rows.
            if (tab == "overview" && customers.Rows.Count > 0)
            {
                int want = customers.Grid.ColumnHeadersHeight + customers.Rows.Count * customers.Grid.RowTemplate.Height + 2;
                if (want < area.Height) customers.Grid.Height = want;
            }
        }

        static int TextHeight(string text, Font f, int width)
        {
            if (string.IsNullOrEmpty(text)) return f.Height;
            Size s = TextRenderer.MeasureText(text, f, new Size(Math.Max(20, width), 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            return Math.Max(f.Height, s.Height) + 2;
        }

        void LayoutExport(int x, int w, int y, int bottom, bool narrow, int exportW, int gap)
        {
            int pad = Dpi.S(18);
            if (!narrow)
            {
                export.SetBounds(x + w - exportW, y, exportW, Math.Min(bottom - y, Dpi.S(400)));
                int iw = exportW - pad * 2, iy = pad;
                exportTitle.SetBounds(pad, iy, iw, Fonts.Heading.Height + 4);
                iy += Fonts.Heading.Height + Dpi.S(6);
                int nh = TextHeight(exportNote.Text, Fonts.Small, iw);
                exportNote.SetBounds(pad, iy, iw, nh);
                iy += nh + Dpi.S(12);
                bPdf.SetBounds(pad, iy, iw, Dpi.S(38));
                iy += Dpi.S(38) + Dpi.S(4);
                int ph = TextHeight(pdfNote.Text, Fonts.Small, iw);
                pdfNote.SetBounds(pad, iy, iw, ph);
                iy += ph + Dpi.S(10);
                bCsv.SetBounds(pad, iy, iw, Dpi.S(38));
                iy += Dpi.S(38) + Dpi.S(10);
                bFleet.SetBounds(pad, iy, iw, Dpi.S(38));
                iy += Dpi.S(38) + Dpi.S(10);
                bStats.SetBounds(pad, iy, iw, Dpi.S(38));
                iy += Dpi.S(38) + pad;
                export.Height = Math.Min(iy, bottom - y);
            }
            else
            {
                // Under the page: the title and the buttons in a row that wraps.
                int bw = (w - pad * 2 - Dpi.S(8) * 3) / 4;
                int h = pad + Fonts.Heading.Height + Dpi.S(10) + Dpi.S(38) + pad;
                export.SetBounds(x, bottom - h, w, h);
                exportTitle.SetBounds(pad, pad, w - pad * 2, Fonts.Heading.Height + 4);
                exportNote.SetBounds(0, 0, 0, 0);
                pdfNote.SetBounds(0, 0, 0, 0);
                int by = pad + Fonts.Heading.Height + Dpi.S(10);
                int bx = pad;
                foreach (FlatButton b in new FlatButton[] { bPdf, bCsv, bFleet, bStats }) { b.SetBounds(bx, by, bw, Dpi.S(38)); bx += bw + Dpi.S(8); }
            }
            export.Invalidate();
        }

        // ---------- theme ----------

        public override void ApplyTheme(Theme t)
        {
            base.ApplyTheme(t);
            Theme.CornerScale = t.Corners;
            foreach (Label l in new Label[] { title, sub, partial, note, sectionTitle, exportTitle, exportNote, pdfNote })
            {
                l.BackColor = l == exportTitle || l == exportNote || l == pdfNote ? t.Card : t.Bg;
                l.ForeColor = l == title || l == sectionTitle || l == exportTitle ? t.Text : l == sub ? t.Text2 : l == partial ? t.WarnFg : t.Text3;
            }
            export.BackColor = t.Card;
            export.Paint -= PaintExport;
            export.Paint += PaintExport;
            tabs.ApplyTheme(t);
            bars.ApplyTheme(t);
            foreach (FlatButton b in new FlatButton[] { bPdf, bCsv, bFleet, bStats }) b.ApplyTheme(t);
            customers.ApplyTheme(t);
            profiles.ApplyTheme(t);
            apps.ApplyTheme(t);
            months.ApplyTheme(t);
            DoLayout();
            Invalidate(true);
        }

        void PaintExport(object sender, PaintEventArgs e)
        {
            if (Theme == null) return;
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            RectangleF rf = new RectangleF(0.5f, 0.5f, export.Width - 1.5f, export.Height - 1.5f);
            Shapes.Fill(g, rf, Dpi.S(12), Theme.Card);
            Shapes.Stroke(g, rf, Dpi.S(12), Theme.Divider, 1f);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (partial.Visible && Theme != null)
            {
                // A bar of the warning colour at the left of the partial-data line.
                using (SolidBrush b = new SolidBrush(Theme.WarnFg)) e.Graphics.FillRectangle(b, partial.Left - Dpi.S(10), partial.Top, Dpi.S(3), partial.Height);
            }
        }

        // ---------- screenshots ----------

        // Made-up data, no network: the demo snapshot with made-up history records of Contoso. Fabrikam gives none, so
        // the page says the numbers past 7 days are partial.
        public override void Shot(ShotRequest r)
        {
            if (Ctx == null) return;
            demoShot = true;
            active = true;
            string want = r != null && !string.IsNullOrEmpty(r.Select) ? r.Select.ToLowerInvariant() : "";
            if (r != null && r.Tab >= 0 && r.Tab < TabIds.Length) want = TabIds[r.Tab];
            DateTime now = DateTime.UtcNow;
            OverviewSnapshot snap = new OverviewLoader(OverviewDemo.Sources(now)).Read(now, true);
            List<IOverviewSource> sources = new List<IOverviewSource>(OverviewDemo.Sources(now));
            sources[0] = new CatalogSource("Contoso", OverviewKinds.Agents, new AgentCatalog(new DemoHistoryStore(now)));
            TimeRange range = Ctx.View != null ? Ctx.View.Range : TimeRange.Default;
            OverviewFilter f = Ctx.View != null ? Ctx.View.Filter(DeviceSides.Both) : new OverviewFilter();
            HistoryCache.Clear();
            report = RangeReport.Build(snap, sources, f, range, now, true);
            yearReport = RangeReport.Build(snap, sources, f, TimeRange.Year, now, true);
            yearKey = Ctx.View != null ? YearKey() : "";
            SetTab(Array.IndexOf(TabIds, want) >= 0 ? want : TabIds[0], false);
        }

        // Records of finished deployments of Contoso over eleven months, none inside the last 8 days (the demo
        // sessions are those).
        sealed class DemoHistoryStore : ISessionStore
        {
            readonly List<StoreEntry> entries = new List<StoreEntry>();

            public DemoHistoryStore(DateTime nowUtc)
            {
                string[] profiles = { "Contoso user-driven", "Contoso self-deploying", "Contoso kiosk" };
                string[] failedItems = { "Contoso VPN Client 5.2", "Microsoft 365 Apps", "Adobe Acrobat Reader" };
                int n = 0;
                for (int day = 9; day < 335; day++)
                {
                    int count = (day * 7 + 3) % 5;
                    if (day % 7 == 5 || day % 7 == 6) count = count / 2;
                    for (int k = 0; k < count; k++)
                    {
                        n++;
                        DeploymentRecord r = new DeploymentRecord();
                        r.Id = "demo" + n.ToString("0000", CultureInfo.InvariantCulture);
                        r.Device = "CONTOSO-LT" + (1000 + n).ToString(CultureInfo.InvariantCulture);
                        r.Kind = "Autopilot";
                        r.Profile = profiles[(n + day) % profiles.Length];
                        bool bad = (n * 11 + day) % 9 == 0;
                        r.Result = bad ? ReportResult.Failed : ReportResult.Done;
                        r.StartUtc = nowUtc.Date.AddDays(-day).AddHours(7 + (n * 5) % 9);
                        r.Seconds = 1500 + (n * 137) % 2400;
                        r.EndUtc = r.StartUtc.Value.AddSeconds(r.Seconds);
                        r.Items = 24;
                        r.Failed = bad ? 1 : 0;
                        r.FailedItem = bad ? failedItems[n % failedItems.Length] : "";
                        StoreEntry e = new StoreEntry();
                        e.Name = DeploymentRecord.BlobName(r.Id);
                        e.ModifiedUtc = nowUtc;
                        foreach (KeyValuePair<string, string> kv in r.Meta()) e.Meta[kv.Key] = kv.Value;
                        entries.Add(e);
                    }
                }
            }

            public string Title { get { return "demo history"; } }
            public void Put(string name, byte[] data, Dictionary<string, string> meta) { }
            public List<StoreEntry> List(string prefix)
            {
                List<StoreEntry> l = new List<StoreEntry>();
                foreach (StoreEntry e in entries) if (e.Name.StartsWith(prefix, StringComparison.Ordinal)) l.Add(e);
                return l;
            }
            public byte[] Get(string name) { return new byte[0]; }
        }
    }

    public sealed partial class MainForm
    {
        IShellPage MakeReportsPage()
        {
            ReportsActions a = new ReportsActions();
            a.OpenStatistics = delegate (int hours) { Safe.Run(delegate { OpenStatsFor(hours); }); };
            a.CustomerReport = delegate (OverviewFilter f, int days) { Safe.Run(delegate { OverviewReport(f, days); }); };
            a.SaveCsv = delegate (RangeReport r) { Safe.Run(delegate { SaveRangeCsv(r); }); };
            a.SaveFleet = delegate (RangeReport r) { Safe.Run(delegate { SaveFleetReport(r); }); };
            return new V3ReportsPage(a);
        }

        // Statistics, as OpenStats opens it, with the period that covers the time range.
        void OpenStatsFor(int hours)
        {
            bool demo = overviewDemo;
            AgentCatalog c = demo ? new AgentCatalog(new DemoAgentStore()) : agentCatalog as AgentCatalog;
            if (c == null)
            {
                using (RemoteDialog r = new RemoteDialog(RemoteDialog.Agents, theme, null, null, false))
                {
                    r.NamesOnly = true;
                    r.ShowDialog(this);
                    if (r.Catalog != null) agentCatalog = r.Catalog;
                }
                c = agentCatalog as AgentCatalog;
                if (c == null) return;
            }
            using (StatsDialog d = new StatsDialog(theme, c, demo))
            {
                d.Side = StatsSide;
                d.PresetHours = hours;
                d.ShowDialog(this);
                if (d.Picked == null) return;
                watchedCustomer = demo ? null : CustomerUi.CurrentName;
                demoOpen = demo;
                Begin(Engine.ForRemote(d.Catalog.Open(d.Picked), d.Picked), true);
            }
        }

        string AskCsvPath(string name)
        {
            using (SaveFileDialog d = new SaveFileDialog())
            {
                d.Filter = "CSV (*.csv)|*.csv";
                d.FileName = name;
                return d.ShowDialog(this) == DialogResult.OK ? d.FileName : null;
            }
        }

        void SaveRangeCsv(RangeReport r)
        {
            if (r == null || r.Rows.Count == 0) return;
            string path = AskCsvPath("TrackVice-deployments-" + DateTime.Now.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture) + ".csv");
            if (path == null) return;
            LocalFiles.Export(path, DataExport.RangeCsv(r.Rows, DateTime.UtcNow), new UTF8Encoding(true));
            Status("Saved " + r.Rows.Count + (r.Rows.Count == 1 ? " deployment to " : " deployments to ") + path + (r.Partial ? ". The list is partial: older records are missing." : "."));
        }

        void SaveFleetReport(RangeReport r)
        {
            if (r == null || r.Rows.Count == 0) return;
            string path = AskReportPath("TrackVice-fleet-" + DateTime.Now.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture) + ".html");
            if (path == null) return;
            DateTime now = DateTime.UtcNow;
            string html = Report.FleetHtml(r.Fleet(), r.Range.Label, now);
            LocalFiles.Export(path, html, new UTF8Encoding(false));
            Status("Saved the fleet report to " + path + (r.Partial ? ". It is partial: older records are missing." : "."));
            OpenFile(path);
        }
    }
}
