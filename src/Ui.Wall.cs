namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Drawing.Drawing2D;
    using System.Globalization;
    using System.Threading;
    using System.Windows.Forms;

    // Every device with the agent on one screen, for a TV in a staging room. Reads only the list, never a whole session.
    public sealed class WallView : Form
    {
        public RemoteDeployment Picked;
        public readonly AgentCatalog Catalog;
        // Shows the filters when the window opens. Off for screenshots without them.
        public bool FiltersAtStart = true;
        // Whose devices these are, for the header and the tiles. Empty when not known.
        public string Customer
        {
            get { return header.Customer; }
            set { header.Customer = tiles.Customer = value ?? ""; header.Invalidate(); tiles.Invalidate(); }
        }

        static readonly int[] KeepHours = { 1, 2, 4, 8 };
        Theme theme;
        readonly bool demo;
        readonly WallBoard board = new WallBoard();
        readonly WallHeader header = new WallHeader();
        readonly WallTiles tiles = new WallTiles();
        readonly Panel filterRow = new Panel();
        readonly Panel filterBox = new Panel();
        readonly FlowLayoutPanel filters = new FlowLayoutPanel();
        readonly Segmented show = new Segmented("All", "Running", "Failed", "Finished today");
        readonly Segmented keep = new Segmented("1 h", "2 h", "4 h", "8 h");
        readonly TextBox search = new TextBox();
        readonly List<Label> labels = new List<Label>();
        readonly RefreshTimer refresher;
        readonly System.Windows.Forms.Timer clock = new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer hide = new System.Windows.Forms.Timer();
        bool loading, full;
        Rectangle normal;
        Point lastMouse = new Point(-1, -1);
        string error;
        DateTime readAt;
        readonly OfflineBar offline = new OfflineBar();
        readonly ReadStatus connection = new ReadStatus("");
        OfflineBinding offlineBinding;

        public WallView(Theme t, AgentCatalog c, bool isDemo)
        {
            theme = t;
            Catalog = c;
            demo = isDemo;
            Text = "TrackVice wall view";
            Icon = Program.AppIcon();
            Font = Fonts.Ui;
            KeyPreview = true;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            MinimumSize = new Size(Dpi.S(640), Dpi.S(420));
            DialogFit.Keep(this);

            header.Dock = DockStyle.Top;
            header.Height = Dpi.S(96);
            header.Source = demo ? "Demo data: made-up devices." : c.Source;
            if (demo) header.Customer = tiles.Customer = "Contoso";
            header.Close.Click += delegate { Close(); };
            tiles.Dock = DockStyle.Fill;
            tiles.Picked += delegate (object s, EventArgs e) { Pick(tiles.Clicked); };
            tiles.EmptyText = "Reading the uploads…";

            filters.AutoSize = true;
            filters.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            filters.WrapContents = false;
            filters.Padding = new Padding(Dpi.S(14), Dpi.S(10), Dpi.S(14), Dpi.S(10));
            filters.Location = new Point(1, 1);
            show.Margin = new Padding(0, 0, Dpi.S(14), 0);
            show.Changed += Safe.Wrap(delegate { Bind(); });
            search.Width = Dpi.S(240);
            search.BorderStyle = BorderStyle.FixedSingle;
            search.Margin = new Padding(0, Dpi.S(5), Dpi.S(20), 0);
            search.TextChanged += delegate { Safe.Run(Bind); };
            keep.Selected = Math.Max(0, Array.IndexOf(KeepHours, Prefs.GetInt("WallKeepHours", 2)));
            keep.Margin = new Padding(0, 0, Dpi.S(20), 0);
            keep.Changed += Safe.Wrap(delegate
            {
                Prefs.Set("WallKeepHours", KeepHours[keep.Selected].ToString(CultureInfo.InvariantCulture));
                Bind();
            });
            filters.Controls.Add(show);
            filters.Controls.Add(search);
            filters.Controls.Add(Note("Finished devices stay", false));
            filters.Controls.Add(keep);
            filters.Controls.Add(Note("F11 full screen · Esc leaves", true));
            filterBox.Padding = new Padding(1);
            filterBox.Controls.Add(filters);
            filterRow.Dock = DockStyle.Top;
            filterRow.Visible = false;
            filterRow.Controls.Add(filterBox);
            filters.SizeChanged += delegate { PlaceFilters(); };

            Controls.Add(tiles);
            Controls.Add(filterRow);
            Controls.Add(offline);
            Controls.Add(header);
            offlineBinding = new OfflineBinding(this, offline, "wall", delegate { LoadList(); });
            offlineBinding.Follow(connection);
            Watch(this);
            ApplyTheme(t);

            // Every 15 s while a device deploys, every minute when none does, not while minimised (RefreshTimer).
            refresher = new RefreshTimer(this, RefreshKind.List, Modes.Agent, delegate { LoadList(); });
            clock.Interval = 1000;
            clock.Tick += Safe.Wrap(delegate { header.Invalidate(); tiles.Tick(); });
            hide.Interval = 4000;
            hide.Tick += Safe.Wrap(delegate
            {
                if (search.Focused || filterRow.ClientRectangle.Contains(filterRow.PointToClient(Cursor.Position))) return;
                hide.Stop();
                filterRow.Visible = false;
                tiles.ClearHover();
            });
            Load += delegate { SetFull(true); };
            Draw.Follow(this, delegate { return theme; });
            HandleCreated += delegate
            {
                try { Draw.Cue(search, "Search devices and profiles"); } catch (Exception) { }
            };
            Shown += Safe.Wrap(delegate
            {
                if (FiltersAtStart) ShowFilters();
                LoadList();
                refresher.Start();
                clock.Start();
            });
            FormClosed += delegate { KeepDisplayOn(false); refresher.Dispose(); clock.Stop(); hide.Stop(); offlineBinding.Dispose(); };
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        Label Note(string text, bool quiet)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.Margin = new Padding(0, Dpi.S(8), Dpi.S(8), 0);
            l.Tag = quiet ? "quiet" : null;
            labels.Add(l);
            return l;
        }

        // Every control reports mouse moves, so a move anywhere brings the filters back.
        void Watch(Control c)
        {
            c.MouseMove += delegate { Moved(); };
            foreach (Control k in c.Controls) Watch(k);
        }

        void Moved()
        {
            Point p = Cursor.Position;
            if (p == lastMouse) return;
            bool first = lastMouse.X < 0;
            lastMouse = p;
            if (!first) ShowFilters();
        }

        public void ShowFilters()
        {
            PlaceFilters();
            filterRow.Visible = true;
            hide.Stop();
            hide.Start();
        }

        void PlaceFilters()
        {
            filterBox.Size = new Size(filters.Width + 2, filters.Height + 2);
            filterBox.Location = new Point(Dpi.S(24), Dpi.S(12));
            filterRow.Height = filterBox.Height + Dpi.S(12);
        }

        public void ApplyTheme(Theme t)
        {
            theme = t;
            BackColor = t.Bg;
            ForeColor = t.Text;
            header.ApplyTheme(t);
            offline.ApplyTheme(t);
            tiles.ApplyTheme(t);
            show.ApplyTheme(t);
            keep.ApplyTheme(t);
            filterRow.BackColor = t.Bg;
            filterBox.BackColor = t.Divider;
            filters.BackColor = t.Card;
            search.BackColor = t.Field;
            search.ForeColor = t.Text;
            foreach (Label l in labels) { l.BackColor = t.Card; l.ForeColor = "quiet".Equals(l.Tag) ? t.Text3 : t.Text2; }
            Draw.Restyle(this, t);
            Invalidate(true);
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        static extern uint SetThreadExecutionState(uint flags);

        // While the wall is full screen Windows is asked to keep the display on, so a wall screen does not go dark after
        // the minutes of the power plan. As a window, and once it is closed, the power plan decides again.
        void KeepDisplayOn(bool on)
        {
            const uint Continuous = 0x80000000, DisplayRequired = 0x00000002;
            try { SetThreadExecutionState(on ? Continuous | DisplayRequired : Continuous); }
            catch (Exception) { }
        }

        // Full screen covers the whole screen without a border. Otherwise it is a normal window.
        void SetFull(bool on)
        {
            KeepDisplayOn(on);
            Screen sc = Screen.FromPoint(new Point(Left + Width / 2, Top + Height / 2));
            if (on)
            {
                if (!full && FormBorderStyle != FormBorderStyle.None) normal = Bounds;
                full = true;
                FormBorderStyle = FormBorderStyle.None;
                WindowState = FormWindowState.Normal;
                Bounds = sc.Bounds;
            }
            else
            {
                full = false;
                FormBorderStyle = FormBorderStyle.Sizable;
                Rectangle wa = sc.WorkingArea;
                if (normal.Width <= 0 || !wa.IntersectsWith(normal))
                {
                    Size s = new Size(Math.Min(wa.Width, Dpi.S(1280)), Math.Min(wa.Height, Dpi.S(800)));
                    normal = new Rectangle(wa.X + (wa.Width - s.Width) / 2, wa.Y + (wa.Height - s.Height) / 2, s.Width, s.Height);
                }
                Bounds = normal;
            }
            header.Full = full;
            PlaceFilters();
        }

        void LoadList()
        {
            if (loading) return;
            loading = true;
            refresher.Reading();
            if (connection.Offline) connection.Begin();
            ISessionStore st = Catalog.Store;
            Thread th = new Thread(delegate ()
            {
                List<StoreEntry> l = null;
                Exception err = null;
                try { l = st.List(AgentData.Prefix); }
                catch (Exception ex) { err = ex; }
                try
                {
                    if (IsDisposed) return;
                    BeginInvoke((MethodInvoker)delegate
                    {
                        Safe.Run(delegate
                        {
                            loading = false;
                            bool deploying = false;
                            if (l != null) foreach (StoreEntry e in l) if (e != null && e.Name != null && States.IsActive(AgentData.ToDeployment(e, DateTime.UtcNow).State)) { deploying = true; break; }
                            refresher.Deploying = deploying;
                            refresher.Done(false, err);
                            if (err == null) connection.Good(DateTime.UtcNow); else connection.Failed(err, DateTime.UtcNow);
                            // A lost connection is said by the line; the tiles stay as they were.
                            if (err != null && ConnectionLoss.Is(err)) error = null;
                            else if (err != null) error = "Reading failed: " + err.Message + " Trying again " + (refresher.Wait.HasValue ? "in " + (int)refresher.Wait.Value.TotalSeconds + " s." : "when the window is shown.");
                            else
                            {
                                error = null;
                                readAt = DateTime.UtcNow;
                                board.Update(l, readAt);
                            }
                            Bind();
                        });
                    });
                }
                catch (Exception) { }
            });
            th.IsBackground = true;
            th.Start();
        }

        WallFilter Filter
        {
            get { return show.Selected == 1 ? WallFilter.Running : show.Selected == 2 ? WallFilter.Failed : show.Selected == 3 ? WallFilter.FinishedToday : WallFilter.All; }
        }

        void Bind()
        {
            DateTime now = DateTime.UtcNow;
            DateTime today = WallModel.TodayStartUtc(now);
            List<WallTile> l = board.Shown(Filter, search.Text, now, today, TimeSpan.FromHours(KeepHours[Math.Max(0, keep.Selected)]));
            header.Sum = board.Summary(now, today);
            header.Summary = header.Sum.Text();
            header.Shown = l.Count;
            header.Total = board.Tiles.Count;
            string q = search.Text.Trim();
            header.Filter = Filter == WallFilter.All && q.Length == 0 ? "" : "Showing " + (Filter == WallFilter.All ? "all" : Filter == WallFilter.Running ? "running" : Filter == WallFilter.Failed ? "failed" : "finished today") + (q.Length > 0 ? " matching “" + q + "”" : "");
            header.Status = error ?? (readAt.Year > 2000 ? "Updated " + readAt.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture) + ", read " + refresher.Text : "");
            if (board.Tiles.Count == 0) tiles.EmptyText = error ?? (readAt.Year > 2000 ? "No device has uploaded yet.\n\nDevices with the TrackVice agent show here as they upload." : "Reading the uploads…");
            else tiles.EmptyText = "No devices match. Move the mouse to change the filters.";
            tiles.SetTiles(l, board.Tiles);
            header.Invalidate();
        }

        // The filter shown: 0 all, 1 running, 2 failed, 3 finished today.
        public int FilterIndex
        {
            get { return show.Selected; }
            set { show.Selected = value; }
        }

        void Pick(WallTile t)
        {
            if (t == null || t.Entry == null) return;
            Picked = AgentData.ToDeployment(t.Entry, DateTime.UtcNow);
            DialogResult = DialogResult.OK;
            Close();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                if (search.Focused && search.Text.Length > 0) { search.Text = ""; return true; }
                Close();
                return true;
            }
            if (keyData == Keys.F11) { Safe.Run(delegate { SetFull(!full); }); return true; }
            if (keyData == Keys.F5) { Safe.Run(LoadList); return true; }
            if (keyData == (Keys.Control | Keys.F)) { ShowFilters(); search.Focus(); search.SelectAll(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    // The top of the wall: what it is, the counts of today and the time.
    sealed class WallHeader : FlatControl
    {
        public readonly FlatButton Close = new FlatButton("", "");
        public string Summary = "", Source = "", Status = "", Filter = "", Customer = "";
        public WallSummary Sum;
        // How many devices the wall shows, and how many it knows.
        public int Shown, Total;
        public bool Full;
        Font big, mid;

        public WallHeader()
        {
            Close.Compact = true;
            if (Fonts.Icons == null) Close.Text = "Close";
            Close.AccessibleName = "Close the wall";
            Close.AutoWidth();
            Controls.Add(Close);
            big = new Font(Fonts.Title.FontFamily, Dpi.S(30), FontStyle.Bold, GraphicsUnit.Pixel);
            mid = new Font(Fonts.Ui.FontFamily, Dpi.S(19), FontStyle.Regular, GraphicsUnit.Pixel);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { big.Dispose(); mid.Dispose(); }
            base.Dispose(disposing);
        }

        public override void ApplyTheme(Theme t)
        {
            base.ApplyTheme(t);
            BackColor = t.Bg;
            Close.ApplyTheme(t);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Close.Location = new Point(Width - Close.Width - Dpi.S(14), Dpi.S(12));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(T.Bg);
            int pad = Dpi.S(24), m = Dpi.S(48);
            Draw.Mark(g, new RectangleF(pad, Dpi.S(20), m, m));
            int x = pad + m + Dpi.S(16);
            // The clock, with when the list was last read under it.
            string time = DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture);
            int timeW = Draw.Measure("00:00", big).Width + Dpi.S(8);
            int right = Close.Left - Dpi.S(18);
            Draw.Text(g, time, big, new Rectangle(right - timeW, Dpi.S(14), timeW, big.Height + 2), T.Text, Draw.Line | TextFormatFlags.Right);
            string under = Status.Length > 0 ? Status : Source;
            int underW = Math.Min(Dpi.S(520), Draw.Measure(under, Fonts.Ui).Width + Dpi.S(8));
            Draw.Text(g, under, Fonts.Ui, new Rectangle(right - underW, Dpi.S(16) + big.Height, underW, Fonts.Ui.Height + 4), Status.StartsWith("Reading failed") ? T.ErrFg : T.Text3, Draw.Line | TextFormatFlags.Right);

            // The title, how many devices are on the wall, and whose they are.
            int titleR = right - timeW - Dpi.S(24);
            int tw = Math.Min(Draw.Measure("Enrollments", big).Width + Dpi.S(4), Math.Max(0, titleR - x));
            Draw.Text(g, "Enrollments", big, new Rectangle(x, Dpi.S(14), tw, big.Height + 2), T.Text, Draw.Line);
            int cx = x + tw + Dpi.S(12);
            if (Total > 0)
            {
                string count = (Shown < Total ? Shown + " of " + Total : Total.ToString(CultureInfo.InvariantCulture)) + (Total == 1 ? " device" : " devices");
                int cw = Draw.Measure(count, Fonts.UiSemibold).Width + Dpi.S(24), ch = Dpi.S(28);
                if (cx + cw <= titleR)
                {
                    RectangleF chip = new RectangleF(cx, Dpi.S(14) + (big.Height - ch) / 2f + 1, cw, ch);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    Shapes.Fill(g, chip, ch / 2f, T.AccentSoft);
                    Draw.Text(g, count, Fonts.UiSemibold, Rectangle.Round(chip), T.Text, Draw.Line | TextFormatFlags.HorizontalCenter);
                    cx += cw + Dpi.S(14);
                }
            }
            string who = Customer + (Customer.Length > 0 && Filter.Length > 0 ? "  ·  " : "") + Filter;
            if (who.Length > 0 && titleR - cx > Dpi.S(60))
                Draw.Text(g, who, mid, new Rectangle(cx, Dpi.S(14), titleR - cx, big.Height + 2), T.Text3, Draw.Line);

            // The counts of today, each with a dot in the colour its tiles have.
            int sy = Dpi.S(18) + big.Height, sx = x, sr = right - Math.Max(underW, timeW) - Dpi.S(16);
            if (Sum == null) Draw.Text(g, Summary, mid, new Rectangle(x, sy, Math.Max(0, sr - x), mid.Height + 4), T.Text2, Draw.Line);
            else
            {
                Part(g, Sum.Running + " running", T.Accent, ref sx, sy, sr);
                if (Sum.Silent > 0) Part(g, Sum.Silent + " with no upload", T.WarnFg, ref sx, sy, sr);
                Part(g, Sum.FinishedToday + " finished today", T.OkFg, ref sx, sy, sr);
                Part(g, Sum.FailedToday + " failed today", Sum.FailedToday > 0 ? T.ErrFg : T.Text3, ref sx, sy, sr);
                if (Sum.Average.HasValue) Part(g, "average " + Txt.DurationShort(Sum.Average) + " today", Color.Empty, ref sx, sy, sr);
            }
            using (Pen p = new Pen(T.Divider)) g.DrawLine(p, pad, Height - 1, Width - pad, Height - 1);
        }

        // One count of the summary. Left out when it no longer fits.
        void Part(Graphics g, string text, Color dot, ref int x, int y, int right)
        {
            int d = Dpi.S(10), gap = Dpi.S(8);
            int w = Draw.Measure(text, mid).Width + Dpi.S(4);
            int need = (dot.IsEmpty ? 0 : d + gap) + w;
            if (x + need > right) { x = right; return; }
            if (!dot.IsEmpty)
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (SolidBrush b = new SolidBrush(dot)) g.FillEllipse(b, x, y + (mid.Height + 4 - d) / 2f, d, d);
                x += d + gap;
            }
            Draw.Text(g, text, mid, new Rectangle(x, y, w, mid.Height + 4), T.Text2, Draw.Line);
            x += w + Dpi.S(22);
        }
    }

    // The tiles, one per device, in a grid that fits the window.
    sealed class WallTiles : FlatControl
    {
        public string EmptyText = "", Customer = "";
        public WallTile Clicked;
        public event EventHandler Picked;
        List<WallTile> shown = new List<WallTile>(), all = new List<WallTile>();
        readonly List<Rectangle> rects = new List<Rectangle>();
        readonly System.Windows.Forms.Timer anim = new System.Windows.Forms.Timer();
        WallGrid grid;
        int hot = -1, fontH = -1;
        Point lastMove;
        float spin;
        Font name, mid, small, pct, big, empty;
        readonly Dictionary<string, float> progress = new Dictionary<string, float>();

        public WallTiles()
        {
            anim.Interval = 80;
            anim.Tick += delegate
            {
                spin = (spin + 18) % 360;
                for (int i = 0; i < rects.Count && i < shown.Count; i++)
                    if (shown[i].State == WallState.Running) Invalidate(IconRect(rects[i]));
            };
            anim.Start();
            empty = new Font(Fonts.Ui.FontFamily, Dpi.S(22), FontStyle.Regular, GraphicsUnit.Pixel);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { anim.Dispose(); DropFonts(); empty.Dispose(); }
            base.Dispose(disposing);
        }

        void DropFonts()
        {
            foreach (Font f in new Font[] { name, mid, small, pct, big }) if (f != null) f.Dispose();
            name = mid = small = pct = big = null;
        }

        // l is what the filters show; everything is every device of the wall, which the time left learns from.
        // Every device that passes the filters; shown is the page of them that is on the screen (WallPages).
        List<WallTile> filtered = new List<WallTile>();
        int page, pages = 1, pageSeconds;

        public void SetTiles(List<WallTile> l, List<WallTile> everything)
        {
            WallTile keep = hot >= 0 && hot < shown.Count ? shown[hot] : null;
            filtered = l;
            all = everything ?? l;
            foreach (WallTile wt in l) EaseTo(wt);
            TakePage();
            hot = keep == null ? -1 : shown.IndexOf(keep);
            Lay();
            Invalidate();
        }

        // The devices of the page that is shown: as many as fit the screen at the smallest tile size.
        void TakePage()
        {
            int w = Width - Pad * 2, h = Height - Pad - Dpi.S(16);
            WallGrid g = WallGrid.Fit(filtered.Count, w, h, Dpi.S(MinW), Dpi.S(BaseH), Dpi.S(MinH), Dpi.S(16));
            pages = WallPages.Count(filtered.Count, g.Shown);
            int from, count;
            WallPages.Slice(filtered.Count, g.Shown, ref page, out from, out count);
            shown = pages <= 1 ? filtered : filtered.GetRange(from, count);
        }

        // The bar of a tile eases to its new value instead of jumping.
        void EaseTo(WallTile t)
        {
            string key = string.Intern("wall|" + t.Key);
            float to = (float)t.Bar, from;
            if (!progress.TryGetValue(key, out from)) { progress[key] = to; return; }
            if (from == to) return;
            Motion.Animate(from, to, 200, Motion.EaseOut, delegate (float v) { progress[key] = v; Invalidate(); }, key);
        }

        double ShownProgress(WallTile t)
        {
            float v;
            return progress.TryGetValue(string.Intern("wall|" + t.Key), out v) ? v : t.Bar;
        }

        // The pointer has rested for a while: no tile stays lit on the screen in the room.
        public void ClearHover()
        {
            if (hot < 0) return;
            hot = -1;
            Invalidate();
        }

        // Once a second: the times in every tile move on.
        public void Tick()
        {
            // More devices than tiles: the next page every 15 seconds, but not while the pointer rests on a tile.
            if (pages > 1 && hot < 0 && ++pageSeconds >= WallPages.Seconds)
            {
                pageSeconds = 0;
                page = (page + 1) % pages;
                TakePage();
                Lay();
            }
            Invalidate();
        }

        const int BaseH = 214, MinH = 150, MinW = 390;

        int Pad
        {
            get { return Dpi.S(24); }
        }

        void Lay()
        {
            rects.Clear();
            int w = Width - Pad * 2, h = Height - Pad - Dpi.S(16);
            grid = WallGrid.Fit(shown.Count, w, h, Dpi.S(MinW), Dpi.S(BaseH), Dpi.S(MinH), Dpi.S(16));
            for (int i = 0; i < grid.Shown; i++)
            {
                int x, y;
                grid.Cell(i, out x, out y);
                rects.Add(new Rectangle(Pad + x, Dpi.S(16) + y, grid.TileW, grid.TileH));
            }
            if (fontH != grid.TileH) MakeFonts(grid.TileH);
        }

        // Text grows with the tiles, so it stays readable from a distance.
        void MakeFonts(int tileH)
        {
            DropFonts();
            fontH = tileH;
            float k = Math.Max(0.72f, Math.Min(1.25f, tileH / (float)Dpi.S(BaseH)));
            FontFamily semi = Fonts.UiSemibold.FontFamily;
            FontFamily ui = Fonts.Ui.FontFamily;
            FontStyle semiStyle = Fonts.UiSemibold.Style;
            name = new Font(Fonts.Title.FontFamily, Dpi.S(28) * k, Fonts.Title.Style | FontStyle.Bold, GraphicsUnit.Pixel);
            mid = new Font(ui, Dpi.S(19) * k, FontStyle.Regular, GraphicsUnit.Pixel);
            pct = new Font(semi, Dpi.S(18) * k, semiStyle, GraphicsUnit.Pixel);
            small = new Font(ui, Dpi.S(15) * k, FontStyle.Regular, GraphicsUnit.Pixel);
            big = new Font(semi, Dpi.S(44) * k, semiStyle | FontStyle.Bold, GraphicsUnit.Pixel);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            TakePage();
            Lay();
            Invalidate();
        }

        Rectangle IconRect(Rectangle r)
        {
            int s = name == null ? Dpi.S(30) : name.Height;
            int p = Inner(r);
            return new Rectangle(r.Right - p - s, r.Y + p, s, s);
        }

        int Inner(Rectangle r)
        {
            return Math.Max(Dpi.S(12), r.Height / 11);
        }

        static State IconState(WallState s)
        {
            switch (s)
            {
                case WallState.Running: return State.Installing;
                case WallState.Finished: return State.Succeeded;
                case WallState.Failed: return State.Failed;
                default: return State.Unknown;
            }
        }

        // Teal when done, red only for failures, amber when silent or slower than usual, the accent while it runs.
        Color Tone(WallTile t, bool slow)
        {
            switch (t.State)
            {
                case WallState.Running: return slow ? T.WarnFg : T.Accent;
                case WallState.Finished: return T.OkFg;
                case WallState.Failed: return T.ErrFg;
                case WallState.Silent: return T.WarnFg;
                default: return T.Text3;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(T.Bg);
            if (shown.Count == 0)
            {
                Rectangle er = new Rectangle(Pad, Height / 3, Width - Pad * 2, Height / 2);
                Draw.Text(g, EmptyText, empty, er, T.Text3, Draw.Wrap | TextFormatFlags.HorizontalCenter);
                return;
            }
            DateTime now = DateTime.UtcNow;
            for (int i = 0; i < rects.Count && i < shown.Count; i++)
                if (e.ClipRectangle.IntersectsWith(rects[i])) PaintTile(g, shown[i], rects[i], i == hot, now);
            if (pages > 1)
            {
                string more = WallPages.Text(page, pages, filtered.Count);
                Draw.Text(g, more, Fonts.Ui, new Rectangle(Pad, Height - Dpi.S(26), Width - Pad * 2, Dpi.S(20)), T.Text3, Draw.Line | TextFormatFlags.Right);
            }
        }

        void PaintTile(Graphics g, WallTile t, Rectangle r, bool isHot, DateTime now)
        {
            WallTimeLeft eta = WallTimeLeft.For(t, all, now);
            bool slow = eta != null && eta.Over;
            Color c = Tone(t, slow);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF box = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1.5f, r.Height - 1.5f);
            Color bg = t.State == WallState.Failed ? Theme.Mix(T.Card, T.ErrFg, T.IsDark ? 0.10f : 0.06f) : T.Card;
            if (isHot) bg = Theme.Mix(bg, T.Accent, 0.08f);
            float rad = Dpi.S(12);
            Shapes.Fill(g, box, rad, bg);
            // The coloured edge says the state at a glance from across the room.
            GraphicsState st = g.Save();
            using (GraphicsPath clip = Shapes.Round(box, rad)) g.SetClip(clip);
            using (SolidBrush b = new SolidBrush(c)) g.FillRectangle(b, r.X, r.Y, Dpi.S(6), r.Height);
            g.Restore(st);
            Shapes.Stroke(g, box, rad, isHot ? T.Accent : t.State == WallState.Failed ? Theme.Mix(T.Divider, T.ErrFg, 0.45f) : T.Divider, isHot ? 2f : 1f);

            int p = Inner(r);
            int x = r.X + p + Dpi.S(6), w = r.Right - p - x;
            int y = r.Y + p;
            Rectangle ic = IconRect(r);
            StateLook.Icon(g, IconState(t.State), new RectangleF(ic.X + 2, ic.Y + 2, ic.Width - 4, ic.Height - 4), T, spin);
            Draw.Text(g, Fit.Text(t.Device, name, ic.X - Dpi.S(10) - x), name, new Rectangle(x, y, ic.X - Dpi.S(10) - x, name.Height + 2), T.Text, Draw.Line);
            y += name.Height + Dpi.S(2);
            // Whose device it is and what it deploys. The customer is left out where the device name starts with it.
            string who = t.User ?? "";
            if (Customer.Length > 0 && (t.Device == null || !t.Device.StartsWith(Customer, StringComparison.OrdinalIgnoreCase))) who = Customer + (who.Length > 0 ? " · " : "") + who;
            if (t.Deployment.Length > 0) who += (who.Length > 0 ? " · " : "") + t.Deployment;
            Draw.Text(g, Fit.Text(who, small, w), small, new Rectangle(x, y, w, small.Height + 2), T.Text2, Draw.Line);
            y += small.Height;

            // The big percent, with the time left above a thick bar beside it.
            int bottomY = r.Bottom - p - small.Height;
            int free = bottomY - y;
            int rowH = big.Height;
            int barH = Math.Max(Dpi.S(10), r.Height / 15);
            int lineH = mid.Height + 2;
            int gapY = Math.Max(Dpi.S(2), (free - rowH - lineH) / 3);
            int rowY = y + gapY;
            // The percent the other pages show, or the count of items done where the wall has only the list of uploads.
            string percent = (t.Known ?? t.Done).ToString(CultureInfo.InvariantCulture);
            string unit = t.Known.HasValue ? "%" : t.CountOnly ? "done" : "of " + t.Items.ToString(CultureInfo.InvariantCulture);
            int pw = Draw.Measure("100", big).Width + Dpi.S(2);
            Draw.Text(g, percent, big, new Rectangle(x, rowY, pw, rowH), T.Text, Draw.Line | TextFormatFlags.Right);
            int sw = Draw.Measure(unit, pct).Width + Dpi.S(2);
            Draw.Text(g, unit, pct, new Rectangle(x + pw + Dpi.S(2), rowY + (int)(rowH * 0.80f) - pct.Height, sw, pct.Height + 2), T.Text3, Draw.Line);
            int bx = x + pw + sw + Dpi.S(16), bw = Math.Max(10, r.Right - p - bx);
            int etaH = eta != null ? small.Height + Dpi.S(5) : 0;
            float barY = rowY + (rowH - etaH - barH) / 2f + etaH;
            if (eta != null)
            {
                int ey = (int)barY - etaH;
                string detail = eta.Detail;
                int dw = Draw.Measure(detail, small).Width + Dpi.S(4);
                bool room = dw + Draw.Measure(eta.Words, small).Width + Dpi.S(14) <= bw;
                Draw.Text(g, eta.Words, small, new Rectangle(bx, ey, room ? bw - dw - Dpi.S(10) : bw, small.Height + 2), slow ? T.WarnFg : T.Text, Draw.Line);
                if (room) Draw.Text(g, detail, small, new Rectangle(bx + bw - dw, ey, dw, small.Height + 2), T.Text3, Draw.Line | TextFormatFlags.Right);
            }
            // No bar where the total is not known: a bar says how much is left.
            if (!t.CountOnly) StateLook.Bar(g, new RectangleF(bx, barY, bw, barH), ShownProgress(t), c, Theme.Mix(bg, T.Text3, T.IsDark ? 0.22f : 0.18f));
            else Draw.Text(g, DevicePercent.NoTotalShort, small, new Rectangle(bx, (int)barY - small.Height / 2 + barH / 2, bw, small.Height + 2), T.Text3, Draw.Line);

            // What runs now and how many items are done.
            int curY = rowY + rowH + gapY;
            string line = t.Line(now);
            string count = t.Known.HasValue && t.Items > 0 && t.State != WallState.Finished ? t.Done + " of " + t.Items : "";
            int cw = count.Length > 0 ? Draw.Measure(count, mid).Width + Dpi.S(4) : 0;
            Color lc = t.State == WallState.Failed ? T.ErrFg : t.State == WallState.Silent ? T.WarnFg : t.State == WallState.Finished ? T.OkFg : T.Text;
            Draw.Text(g, Fit.Text(line, mid, w - cw - Dpi.S(10)), mid, new Rectangle(x, curY, w - cw - Dpi.S(10), mid.Height + 2), lc, Draw.Line);
            if (cw > 0) Draw.Text(g, count, mid, new Rectangle(r.Right - p - cw, curY, cw, mid.Height + 2), T.Text3, Draw.Line | TextFormatFlags.Right);

            TimeSpan? el = t.Elapsed(now);
            string left = el.HasValue ? (t.Final ? "Took " : "Running for ") + Txt.DurationShort(el) : "";
            if (!string.IsNullOrEmpty(t.Version)) left += (left.Length > 0 ? " · " : "") + AgentVersions.Header(t.Version);
            string right = "Last upload " + Txt.Ago(t.LastUtc, now);
            int rw = Draw.Measure(right, small).Width + Dpi.S(4);
            Draw.Text(g, left, small, new Rectangle(x, bottomY, w - rw - Dpi.S(10), small.Height + 2), T.Text3, Draw.Line);
            Draw.Text(g, right, small, new Rectangle(r.Right - p - rw, bottomY, rw, small.Height + 2), t.State == WallState.Silent ? T.WarnFg : T.Text3, Draw.Line | TextFormatFlags.Right);
        }

        int HitTest(Point pt)
        {
            for (int i = 0; i < rects.Count && i < shown.Count; i++) if (rects[i].Contains(pt)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            Point p = PointToScreen(e.Location);
            if (p == lastMove) { base.OnMouseMove(e); return; }
            lastMove = p;
            int i = HitTest(e.Location);
            if (i != hot)
            {
                if (hot >= 0 && hot < rects.Count) Invalidate(Grow(rects[hot]));
                hot = i;
                if (hot >= 0) Invalidate(Grow(rects[hot]));
                Cursor = hot >= 0 ? Cursors.Hand : Cursors.Default;
            }
            base.OnMouseMove(e);
        }

        static Rectangle Grow(Rectangle r)
        {
            r.Inflate(2, 2);
            return r;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (hot >= 0) { hot = -1; Invalidate(); }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            int i = HitTest(e.Location);
            if (i < 0) return;
            Clicked = shown[i];
            if (Picked != null) Picked(this, EventArgs.Empty);
        }
    }

    public sealed partial class MainForm
    {
        // The wall view of the devices with the agent. Without a location it uses the one of this window or the current customer.
        void OpenWall(string upload, bool demo)
        {
            if (!demo) Telemetry.Count("wall");
            AgentCatalog c = null;
            if (demo) c = new AgentCatalog(new WallDemoStore());
            else if (!string.IsNullOrWhiteSpace(upload))
            {
                try { c = new AgentCatalog(Stores.Open(upload)); }
                catch (Exception ex) { Status("The wall view could not open the upload location: " + ex.Message); return; }
            }
            else
            {
                c = agentCatalog as AgentCatalog;
                if (c == null)
                {
                    try
                    {
                        Customer cu = CustomerUi.Book.Current;
                        if (cu != null && !string.IsNullOrWhiteSpace(cu.AgentLocation)) { c = new AgentCatalog(Stores.Open(cu.AgentLocation)); agentCatalog = c; }
                    }
                    catch (Exception) { c = null; }
                }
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
            }
            using (WallView w = new WallView(theme, c, demo))
            {
                if (!demo && string.IsNullOrWhiteSpace(upload)) w.Customer = CustomerUi.CurrentName;
                w.ShowDialog(this);
                if (w.Picked == null) return;
                watchedCustomer = demo ? null : CustomerUi.CurrentName;
                Begin(Engine.ForRemote(c.Open(w.Picked), w.Picked), true);
            }
        }
    }
}
