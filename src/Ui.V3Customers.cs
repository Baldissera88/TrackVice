namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Drawing;
    using System.Threading;
    using System.Windows.Forms;

    // The windows a customer card opens. The page itself opens nothing: every action is a window that exists already.
    public sealed class V3CustomersHost
    {
        // How the last Check my setup ended.
        public Func<CheckLevel> LastCheck;
        public Action<Customer> Check, KeepData, LiveView, Edit, CustomerCode, Remove, OpenShare;
        // Clean up devices, Hide from the dashboard and Hidden devices, in the More menu of a card.
        public Action<Customer> CleanUp, HideDevices, ShowHidden;
        // Add the agent to a task sequence, for the customer of the card.
        public Action<Customer> TsAgent;
        // Add the agent: Set up a customer for a customer that is read from Intune so far (3.1.5).
        public Action<Customer> AddAgent;
        // Add Intune or Add a task sequence (SetupWays): the guide at that part, for a customer that has storage.
        public Action<Customer, string> AddWay;
        // How its devices get the agent, as recorded on this PC, and whether a way can be added here.
        public Func<CustomerWays> Ways;
        public Func<Customer, bool> CanAddWay;
        // The window for two customers that are probably one.
        public Action<CustomerPair> SameCustomers;
        public Action PublishUpdate, AddCustomer, ManageCustomers;
        public Func<Theme> Theme;
        public Action<string> Status;
        public Func<string, bool> HasCode;
    }

    // One customer: where its data goes, its numbers, the first thing to fix, and the buttons.
    public sealed class CustomerCardView : Panel, IThemed, IMeasured
    {
        public const string ActAction = "action", ActCheck = "check", ActKeep = "keep", ActMore = "more", ActTs = "ts";

        public readonly CustomerCard Card;
        // The customer chosen at the top of the window: the card gets the accent border.
        public bool Highlight;
        // "Checked 10:42" after Check all or Check my setup.
        public string CheckedText = "";
        public Action<CustomerCardView, string> Acted;
        readonly FlatButton bAction, bCheck, bKeep, bMore;
        readonly bool showKeep;
        Theme T = Theme.Light();

        sealed class Plan
        {
            public Rectangle Head, Note;
            // The quiet line of an older task sequence package, and its link; empty when there is none.
            public Rectangle Ts, TsLink;
            public Rectangle[] Tiles = new Rectangle[4];
            public Rectangle[] Buttons;
            public int Height;
        }

        public CustomerCardView(CustomerCard card)
        {
            Card = card;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            AccessibleName = card.Name + ", " + card.State + (card.TsNote.Length > 0 ? ", " + card.TsNote : "");
            AccessibleRole = AccessibleRole.Grouping;
            bAction = Button(card.ActionText, ActAction, true);
            bCheck = Button("Check my setup", ActCheck, false);
            bKeep = Button("Keep data\u2026", ActKeep, false);
            bMore = Button("More \u25be", ActMore, false);
            bMore.Quiet = true;
            bMore.Outline = false;
            bMore.AutoWidth();
            showKeep = card.HasStorage && !card.IsShare;
            bKeep.Visible = showKeep;
            Controls.Add(bAction);
            Controls.Add(bCheck);
            Controls.Add(bKeep);
            Controls.Add(bMore);
        }

        FlatButton Button(string text, string act, bool main)
        {
            FlatButton b = new FlatButton(text, null);
            b.Outline = true;
            b.Height = Dpi.S(34);
            b.AutoWidth();
            // A screen reader hears which customer the button is for.
            b.AccessibleName = text.TrimEnd('\u2026', '\u25be', ' ') + " for " + Card.Name;
            string a = act;
            b.Click += Safe.Wrap(delegate { if (Acted != null) Acted(this, a); });
            return b;
        }

        // Where the menu of More opens.
        public Control MoreButton
        {
            get { return bMore; }
        }

        public void ApplyTheme(Theme t)
        {
            T = t;
            BackColor = t.Card;
            foreach (Control c in Controls)
            {
                IThemed th = c as IThemed;
                if (th != null) th.ApplyTheme(t);
            }
            Invalidate();
        }

        public int Measure(int width)
        {
            return Make(width).Height;
        }

        Plan Make(int width)
        {
            Plan p = new Plan();
            int pad = Dpi.S(20), gap = Dpi.S(8), inner = Math.Max(Dpi.S(120), width - pad * 2);
            int y = pad;
            p.Head = new Rectangle(pad, y, inner, Dpi.S(44));
            y += Dpi.S(44) + Dpi.S(14);
            int cols = inner >= Dpi.S(400) ? 4 : 2;
            int tw = (inner - gap * (cols - 1)) / cols, th = Dpi.S(58);
            for (int i = 0; i < 4; i++)
                p.Tiles[i] = new Rectangle(pad + (i % cols) * (tw + gap), y + (i / cols) * (th + gap), tw, th);
            int rows = 4 / cols;
            y += rows * th + (rows - 1) * gap + Dpi.S(14);
            int noteW = inner - Dpi.S(18);
            string note = Note();
            int nh = Math.Max(Fonts.Ui.Height, Draw.WrapHeight(note, Fonts.Ui, noteW));
            p.Note = new Rectangle(pad, y, inner, nh);
            y += nh;
            if (Card.TsNote.Length > 0)
            {
                // Under the note, quieter: "Task sequence package has 3.1.2 · Update".
                y += Dpi.S(6);
                int lh = Fonts.Small.Height + 2;
                string lead = Card.TsNote + " ·";
                int lw = Math.Min(inner - Dpi.S(18), Draw.Measure(lead, Fonts.Small).Width + Dpi.S(5));
                int kw = Draw.Measure(TsPackageCheck.CardLink, Fonts.SmallSemibold).Width + 2;
                p.Ts = new Rectangle(pad + Dpi.S(18), y, lw, lh);
                p.TsLink = new Rectangle(Math.Min(p.Ts.Right, pad + inner - kw), y, kw, lh);
                y += lh;
            }
            y += Dpi.S(14);
            FlatButton[] bs = { bAction, bCheck, bKeep, bMore };
            FitButtons(bs, inner, gap);
            List<Rectangle> rs = new List<Rectangle>();
            int x = pad, bh = Dpi.S(34), rowTop = y;
            foreach (FlatButton b in bs)
            {
                if (b == bKeep && !showKeep) { rs.Add(Rectangle.Empty); continue; }
                if (x > pad && x + b.Width > pad + inner) { x = pad; rowTop += bh + gap; }
                rs.Add(new Rectangle(x, rowTop, b.Width, bh));
                x += b.Width + gap;
            }
            p.Buttons = rs.ToArray();
            p.Height = rowTop + bh + pad;
            return p;
        }

        // The buttons stay on one row: when they do not fit with their usual padding, they take the compact padding
        // first, and only wrap when even that is too wide.
        void FitButtons(FlatButton[] bs, int inner, int gap)
        {
            bool compact = RowWidth(bs, false, gap) > inner;
            foreach (FlatButton b in bs)
            {
                if (b.Compact == compact) continue;
                b.Compact = compact;
                b.AutoWidth();
            }
        }

        int RowWidth(FlatButton[] bs, bool compact, int gap)
        {
            int w = 0, n = 0;
            foreach (FlatButton b in bs)
            {
                if (b == bKeep && !showKeep) continue;
                int pad = Dpi.S(b.Compact ? 10 : 14) * 2, want = Dpi.S(compact ? 10 : 14) * 2;
                w += b.Width - pad + want;
                n++;
            }
            return w + gap * Math.Max(0, n - 1);
        }

        string Note()
        {
            return string.IsNullOrEmpty(CheckedText) ? Card.Note : Card.Note + " " + CheckedText;
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (Width <= 0) return;
            Plan p = Make(Width);
            FlatButton[] bs = { bAction, bCheck, bKeep, bMore };
            for (int i = 0; i < bs.Length; i++) if (!p.Buttons[i].IsEmpty) bs[i].Bounds = p.Buttons[i];
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Bg);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            bool warn = Card.ToFix > 0;
            Shapes.Fill(g, r, Dpi.S(14), T.Card);
            if (Highlight) Shapes.Stroke(g, r, Dpi.S(14), T.Accent, 2f);
            else Shapes.Stroke(g, r, Dpi.S(14), warn ? T.WarnFg : T.Divider, 1f);
            Plan p = Make(Width);

            // The initial, the name and where the data goes, and the state.
            Rectangle h = p.Head;
            Rectangle sq = new Rectangle(h.X, h.Y, h.Height, h.Height);
            Shapes.Fill(g, sq, Dpi.S(10), T.AccentSoft);
            Draw.Text(g, Card.Initial, Fonts.Heading, sq, T.Accent, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            Size cs = Draw.Measure(Card.State, Fonts.SmallSemibold);
            Rectangle chip = new Rectangle(h.Right - cs.Width - Dpi.S(20), h.Y + (h.Height - cs.Height - Dpi.S(8)) / 2, cs.Width + Dpi.S(20), cs.Height + Dpi.S(8));
            int tx = sq.Right + Dpi.S(12);
            int tw = Math.Max(Dpi.S(40), chip.X - Dpi.S(10) - tx);
            Draw.Text(g, Card.Name, Fonts.Heading, new Rectangle(tx, h.Y + Dpi.S(2), tw, Fonts.Heading.Height + 2), T.Text, Draw.Line);
            Draw.Text(g, Card.Store, Fonts.Small, new Rectangle(tx, h.Y + Dpi.S(4) + Fonts.Heading.Height, tw, Fonts.Small.Height + 2), T.Text2, Draw.Line);
            Color chipFg = warn || Card.Unfinished ? T.WarnFg : Card.NotChecked ? T.Text2 : T.OkFg;
            Color chipBg = warn || Card.Unfinished ? T.WarnBg : Card.NotChecked ? T.CardAlt : Theme.Mix(T.Card, T.OkFg, 0.16f);
            Shapes.Fill(g, chip, chip.Height / 2f, chipBg);
            Draw.Text(g, Card.State, Fonts.SmallSemibold, chip, chipFg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

            // The four numbers.
            string[] labels = { Card.DevicesLabel, "Agents", "Data kept", "Live view" };
            string[] values = { Card.Devices, Card.Agents, Card.Keep, Card.Live };
            for (int i = 0; i < 4; i++)
            {
                Rectangle t = p.Tiles[i];
                Shapes.Fill(g, t, Dpi.S(10), T.CardAlt);
                string label = labels[i];
                // "Devices, last 7 days" when it fits, else "Devices, 7 d".
                if (i == 0 && Draw.Measure(label, Fonts.Small).Width > t.Width - Dpi.S(14)) label = Card.DevicesLabelShort;
                Draw.Text(g, label, Fonts.Small, new Rectangle(t.X + Dpi.S(10), t.Y + Dpi.S(8), t.Width - Dpi.S(14), Fonts.Small.Height + 2), T.Text2, Draw.Line);
                Draw.Text(g, values[i], Fonts.Heading, new Rectangle(t.X + Dpi.S(10), t.Y + Dpi.S(10) + Fonts.Small.Height, t.Width - Dpi.S(14), Fonts.Heading.Height + 2), T.Text, Draw.Line);
            }

            // The note: the first thing to fix, or a remark.
            Color nc = Card.NoteIsProblem ? T.WarnFg : T.Text2;
            int dot = Dpi.S(8);
            using (SolidBrush b = new SolidBrush(nc))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.FillEllipse(b, p.Note.X, p.Note.Y + (Fonts.Ui.Height - dot) / 2, dot, dot);
            }
            Draw.Text(g, Note(), Fonts.Ui, new Rectangle(p.Note.X + Dpi.S(18), p.Note.Y, p.Note.Width - Dpi.S(18), p.Note.Height), nc, Draw.Wrap);
            if (!p.Ts.IsEmpty)
            {
                Draw.Text(g, Fit.Text(Card.TsNote + " ·", Fonts.Small, p.Ts.Width), Fonts.Small, p.Ts, T.Text3, Draw.Line);
                Draw.Text(g, TsPackageCheck.CardLink, Fonts.SmallSemibold, p.TsLink, Theme.Readable(T.Accent, T.Card), Draw.Line);
            }
        }

        // The link of the task sequence line: a click opens the task sequence window for this customer.
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Cursor = Card.TsNote.Length > 0 && Make(Width).TsLink.Contains(e.Location) ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left || Card.TsNote.Length == 0 || !Make(Width).TsLink.Contains(e.Location)) return;
            Safe.Run(delegate { if (Acted != null) Acted(this, ActTs); });
        }
    }

    // The top of the page: title, one line, and the page buttons.
    sealed class CustomersHead : Panel, IThemed, IMeasured
    {
        public readonly FlatButton bCheckAll, bManage, bAdd;
        public string Line = "Each customer's storage, agents, live view and data kept, with what needs doing.";
        public string Extra = "";
        Theme T = Theme.Light();

        public CustomersHead()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            bCheckAll = new FlatButton("Check all", null);
            bCheckAll.Outline = true;
            bManage = new FlatButton("Manage customers", null);
            bManage.Outline = true;
            bAdd = new FlatButton("Set up a customer", null);
            bAdd.Primary = true;
            foreach (FlatButton b in new FlatButton[] { bCheckAll, bManage, bAdd })
            {
                b.Height = Dpi.S(34);
                b.AutoWidth();
                Controls.Add(b);
            }
        }

        public void ApplyTheme(Theme t)
        {
            T = t;
            BackColor = t.Bg;
            foreach (Control c in Controls)
            {
                IThemed th = c as IThemed;
                if (th != null) th.ApplyTheme(t);
            }
            Invalidate();
        }

        int TitleHeight { get { return Fonts.Display.Height + Dpi.S(4); } }

        // The buttons sit at the right of the title, or under it when the window is narrow.
        bool Wide(int width)
        {
            int need = bCheckAll.Width + bManage.Width + bAdd.Width + Dpi.S(20) + Dpi.S(280);
            return width >= need + Dpi.S(260);
        }

        public int Measure(int width)
        {
            int w = Math.Max(Dpi.S(200), width - Dpi.S(64));
            int h = Dpi.S(28) + TitleHeight + Dpi.S(4) + Fonts.Ui.Height;
            if (Extra.Length > 0) h += Dpi.S(4) + Math.Max(Fonts.Small.Height, Draw.WrapHeight(Extra, Fonts.Small, w));
            if (!Wide(width)) h += Dpi.S(12) + Dpi.S(34);
            return h + Dpi.S(14);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int right = Width - Dpi.S(32), gap = Dpi.S(10);
            if (Wide(Width))
            {
                int y = Dpi.S(28) + (TitleHeight + Dpi.S(4) + Fonts.Ui.Height - Dpi.S(34)) / 2;
                bAdd.Location = new Point(right - bAdd.Width, y);
                bManage.Location = new Point(bAdd.Left - gap - bManage.Width, y);
                bCheckAll.Location = new Point(bManage.Left - gap - bCheckAll.Width, y);
            }
            else
            {
                int y = Dpi.S(28) + TitleHeight + Dpi.S(4) + Fonts.Ui.Height + Dpi.S(12);
                int x = Dpi.S(32);
                bCheckAll.Location = new Point(x, y);
                bManage.Location = new Point(bCheckAll.Right + gap, y);
                bAdd.Location = new Point(bManage.Right + gap, y);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(T.Bg);
            int x = Dpi.S(32), y = Dpi.S(28);
            Draw.Text(g, "Customers", Fonts.Display, new Rectangle(x, y, Width - x, TitleHeight), T.Text, Draw.Line);
            y += TitleHeight + Dpi.S(4);
            Draw.Text(g, Line, Fonts.Ui, new Rectangle(x, y, Width - x * 2, Fonts.Ui.Height + 2), T.Text2, Draw.Line);
            if (Extra.Length == 0) return;
            int ey = y + Fonts.Ui.Height + Dpi.S(4);
            if (!Wide(Width)) ey += Dpi.S(12) + Dpi.S(34);
            Draw.Text(g, Extra, Fonts.Small, new Rectangle(x, ey, Width - x * 2, Draw.WrapHeight(Extra, Fonts.Small, Width - x * 2) + 2), T.Text3, Draw.Wrap);
        }
    }

    // Customers in the new layout: one card for each customer in the book, from what the Overview read and what is
    // kept on this PC. The Devices number follows the shared time range. The page opens no storage and changes no
    // customer in use: the buttons open the windows that exist.
    public sealed class V3CustomersPage : ShellPage
    {
        readonly V3CustomersHost host;
        readonly CustomersHead head = new CustomersHead();
        readonly Panel scroll = new Panel();
        // Under the head: the customers that are probably one, each with Merge… or Open.
        readonly SameCustomerLines same = new SameCustomerLines();
        List<CustomerPair> pairs = new List<CustomerPair>();
        List<MergePlan> pairPlans = new List<MergePlan>();
        string sameShown = "";
        readonly List<CustomerCardView> views = new List<CustomerCardView>();
        readonly Dictionary<string, string> checkedAt = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, DateTime> linkEnds = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        bool active, laying;
        int req;
        string highlight;
        // Made-up data for --shot and demo: no book, no network.
        IList<Customer> demoCustomers;
        OverviewSnapshot demoSnap;
        Dictionary<string, int> demoCounts;
        string demoPublished;
        ContextMenuStrip menu;
        Label empty;

        public V3CustomersPage(V3CustomersHost host)
        {
            this.host = host;
            AccessibleName = "Customers";
            head.Dock = DockStyle.Top;
            scroll.Dock = DockStyle.Fill;
            scroll.AutoScroll = true;
            Controls.Add(scroll);
            Controls.Add(same);
            Controls.Add(head);
            same.Opened = delegate (CustomerPair p)
            {
                if (demoCustomers != null) { if (host.Status != null) host.Status("These are made-up customers. Nothing opens."); return; }
                if (host.SameCustomers != null) Done(delegate { host.SameCustomers(p); });
            };
            head.bCheckAll.Click += Safe.Wrap(delegate { CheckAll(); });
            head.bManage.Click += Safe.Wrap(delegate { Done(delegate { host.ManageCustomers(); }); });
            head.bAdd.Click += Safe.Wrap(delegate { Done(delegate { host.AddCustomer(); }); });
            head.bCheckAll.AccessibleName = "Check all customers";
            scroll.Resize += delegate { LayoutCards(); };
            Resize += delegate { SetHead(); };
            Theme = host.Theme != null ? host.Theme() : Theme.Light();
        }

        public override string Id { get { return ShellPages.Customers; } }
        public override string Title { get { return "Customers"; } }
        public override bool UsesTimeRange { get { return true; } }
        public override bool UsesCustomerFilter { get { return true; } }
        public override bool UsesSnapshot { get { return true; } }

        public override void ApplyTheme(Theme t)
        {
            base.ApplyTheme(t);
            head.ApplyTheme(t);
            same.ApplyTheme(t);
            scroll.BackColor = t.Bg;
            foreach (CustomerCardView v in views) v.ApplyTheme(t);
            if (empty != null) { empty.BackColor = t.Bg; empty.ForeColor = t.Text2; }
            LayoutCards();
        }

        public override void Activate(ShellContext ctx, string state)
        {
            base.Activate(ctx, state);
            active = true;
            if (Theme == null) Theme = ctx.Theme != null ? ctx.Theme() : Theme.Light();
            Rebuild(true);
        }

        public override void Deactivate()
        {
            active = false;
            // Results of a read that is still running are dropped.
            req++;
            if (menu != null) { menu.Close(); }
        }

        public override void RangeChanged(TimeRange r) { if (active) Rebuild(false); }

        public override void CustomerChanged(string customer)
        {
            highlight = string.IsNullOrEmpty(customer) ? null : customer;
            ApplyHighlight(true);
        }

        public override void SnapshotChanged() { if (active) Rebuild(false); }

        public override void RefreshNow(bool force)
        {
            if (Ctx != null && Ctx.ReadSnapshot != null) Ctx.ReadSnapshot(force);
            if (force) UpdateLocations.ReadUtc = DateTime.MinValue;
            if (active) Rebuild(true);
        }

        public override string SaveState() { return null; }

        // Made-up customers, devices and links, as in the mockup. Never touches the network or the customer book.
        public override void Shot(ShotRequest r)
        {
            DateTime now = DateTime.UtcNow;
            List<Customer> cs = new List<Customer>();
            // --select empty: a PC with no customer yet.
            if (r != null && r.Select == "empty")
            {
                demoCustomers = cs;
                demoSnap = new OverviewSnapshot();
                demoSnap.ReadUtc = now;
                demoCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                demoPublished = null;
                linkEnds = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
                highlight = null;
                active = true;
                if (Theme == null) Theme = Theme.Light();
                Rebuild(false);
                return;
            }
            cs.Add(Demo("Contoso", "stcontosotv01", true, 90));
            cs.Add(Demo("Fabrikam", "stfabrikamtv01", true, 30));
            cs.Add(Demo("Northwind", "stnorthwindtv01", false, 365));
            Customer adatum = new Customer();
            adatum.Name = "Adatum";
            adatum.AgentLocation = @"\\FS01\TrackVice$\Adatum";
            adatum.KeepDays = 30;
            cs.Add(adatum);
            // --select same: two customers in one tenant, one that only holds an SCCM server another one uses, and one
            // that is read from Intune only.
            bool sameDemo = r != null && r.Select == "same";
            if (sameDemo)
            {
                cs.RemoveAll(delegate (Customer x) { return x.Name == "Northwind" || x.Name == "Adatum"; });
                cs.AddRange(SameDemo.Customers());
            }
            OverviewSnapshot snap = new OverviewSnapshot();
            snap.ReadUtc = now;
            AddDemoDevices(snap, "Contoso", 4, "2.9.2", now);
            AddDemoDevices(snap, "Fabrikam", 9, "2.9.0", now);
            AddDemoDevices(snap, "Fabrikam", 5, "2.9.2", now);
            AddDemoDevices(snap, "Northwind", 4, "2.9.2", now);
            Dictionary<string, int> counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            counts["Contoso"] = 64;
            counts["Fabrikam"] = 38;
            counts["Northwind"] = 21;
            counts["Adatum"] = 17;
            if (r != null && r.Select == OverviewDemo.NotReachedSelect) OverviewDemo.MarkNotReached(snap, now);
            demoCustomers = cs;
            demoSnap = snap;
            demoCounts = counts;
            demoPublished = "2.9.2";
            linkEnds = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
            linkEnds["Northwind"] = now.AddDays(2).AddHours(-3);
            // A customer on a file share whose package for task sequences is older.
            tsOlder["Adatum"] = "2.9.0";
            bool more = r.Select == "more";
            // --select unfinished: a customer with storage and one with a share whose devices have no way to get the agent.
            bool unfinished = r.Select == "unfinished";
            if (unfinished)
            {
                cs.Add(Demo("Tailspin Toys", "sttailspintv01", false, 30));
                counts["Tailspin Toys"] = 0;
                counts["Adatum"] = 0;
                tsOlder.Clear();
                demoWays = new CustomerWays();
                foreach (string n in new string[] { "Contoso", "Fabrikam", "Northwind" }) demoWays.RecordIntune(n, AddCustomerRun.GroupName, false, "", "");
            }
            highlight = string.IsNullOrEmpty(r.Select) || more || sameDemo || unfinished ? null : r.Select;
            if (sameDemo)
            {
                linkEnds.Clear();
                tsOlder.Clear();
                counts.Remove("Adatum");
                counts["Northwind TS"] = 17;
                counts["Tailspin Toys"] = 0;
                counts[CustomerBook.DefaultName] = 0;
            }
            active = true;
            if (Theme == null) Theme = Theme.Light();
            Rebuild(false);
            // --select more: the More menu of the first card, open.
            if (more)
            {
                System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
                t.Interval = 700;
                t.Tick += delegate
                {
                    t.Stop();
                    t.Dispose();
                    if (views.Count > 0) ShowMore(views[0], BookCustomer(views[0].Card.Name));
                };
                t.Start();
            }
        }

        static Customer Demo(string name, string account, bool live, int keep)
        {
            Customer c = new Customer();
            c.Name = name;
            c.AgentLocation = "https://" + account + ".blob.core.windows.net/trackvice?sv=2024-11-04&sp=rl&sig=made-up";
            c.KeepDays = keep;
            if (live) { c.Live = LiveViewConfig.New(name); c.Live.On = true; }
            return c;
        }

        static void AddDemoDevices(OverviewSnapshot snap, string customer, int n, string version, DateTime now)
        {
            for (int i = 0; i < n; i++)
            {
                OverviewDevice o = new OverviewDevice();
                o.Customer = customer;
                o.Kind = OverviewKinds.Agents;
                o.D = new RemoteDeployment();
                o.D.Device = customer.ToUpperInvariant() + "-" + version.Replace(".", "") + "-" + i;
                o.D.Key = o.D.Device;
                o.D.Version = version;
                o.D.LastUtc = now.AddHours(-1 - i);
                o.D.State = State.Succeeded;
                snap.Devices.Add(o);
            }
        }

        bool Demoing
        {
            get { return demoCustomers != null || (Ctx != null && Ctx.IsDemo != null && Ctx.IsDemo()); }
        }

        IList<Customer> Customers()
        {
            if (demoCustomers != null) return demoCustomers;
            if (Demoing) return CustomerBook.Demo().All;
            return CustomerUi.Book.All;
        }

        OverviewSnapshot Snapshot()
        {
            if (demoSnap != null) return demoSnap;
            return Ctx != null && Ctx.Snapshot != null ? Ctx.Snapshot() : null;
        }

        TimeRange Range()
        {
            return Ctx != null && Ctx.View != null ? Ctx.View.Range : TimeRange.Default;
        }

        // Builds the cards from the book and the last read. Fast: no storage is read here. The saved live view links
        // are read after, on another thread, and the cards are built again when one ends soon.
        void Rebuild(bool readLinks)
        {
            TimeRange range = Range();
            DateTime now = DateTime.UtcNow;
            OverviewSnapshot snap = Snapshot();
            IList<Customer> customers = Customers();
            // The Devices number: the devices seen in the range, counted as the Devices page counts them. Beyond 7 days
            // the device lists of the range come from the window's cache (read off the UI thread); until they are read
            // the number is the snapshot's, and the page says so.
            RangeListCache lists = Ctx != null ? Ctx.RangeLists : null;
            bool listed = !range.InSnapshot && lists != null && !Demoing && lists.Has(range);
            Dictionary<string, int> counts = demoCounts ?? (snap == null ? null : CustomerCards.CountForRange(snap, listed ? HiddenDevices.Shared.Without(lists.Rows(range), delegate (OverviewDevice o) { return o.Customer; }, delegate (OverviewDevice o) { return o.D == null ? null : o.D.Device; }) : null, range, now));
            bool partial = snap != null && demoCounts == null && !range.InSnapshot && !listed;
            if (snap != null && demoCounts == null && !range.InSnapshot && lists != null && !Demoing && active) ReadLists(lists, range);
            List<CustomerCard> cards = CustomerCards.Build(customers, snap, counts, range, demoCustomers != null ? demoPublished : AgentVersions.PublishedNow(), demoCustomers != null ? null : AgentVersions.PlacesNow(), linkEnds, now);
            CustomerCards.TakeWays(cards, customers, snap, WayOf(), CanAddWay());
            head.Extra = partial ? "Older than 7 days: the Devices number counts the devices seen in the last 7 days." : "";
            foreach (CustomerCard card in cards)
            {
                string inPackage;
                if (tsOlder.TryGetValue(card.Name, out inPackage)) card.TsNote = TsPackageCheck.CardText(inPackage);
            }
            // The customers that are probably one. What this PC keeps for each is read when the page opens or a window
            // closed, not at every refresh.
            if (readLinks || demoCustomers != null) ReadPairs(customers);
            // The lines are made again only when they changed: a refresh does not redraw them.
            System.Text.StringBuilder sig = new System.Text.StringBuilder();
            for (int i = 0; i < pairs.Count; i++) sig.Append(pairs[i].Line).Append('|').Append(SameCustomerUi.ButtonText(i < pairPlans.Count ? pairPlans[i] : null)).Append('\n');
            if (sig.ToString() != sameShown) { sameShown = sig.ToString(); same.Set(pairs, pairPlans); }
            SetHead();
            Show(cards, customers);
            if (readLinks && !Demoing && active) ReadLinks(customers);
            if (readLinks && !Demoing && active) ReadTsPackages(customers);
            if (!Demoing && active) UpdatePlacesUi.RefreshIfStale(delegate { try { BeginInvoke((MethodInvoker)delegate { if (active) Rebuild(false); }); } catch (Exception) { } });
        }

        // The ways as recorded on this PC: read once for the page, not for each card. The demos have their own.
        Func<Customer, CustomerWay> WayOf()
        {
            CustomerWays w = demoWays ?? (Demoing || host.Ways == null ? null : host.Ways());
            if (w == null) return null;
            return delegate (Customer c) { return w.Find(c.Name); };
        }

        Func<Customer, bool> CanAddWay()
        {
            if (Demoing) return delegate { return true; };
            return host.CanAddWay;
        }

        CustomerWays demoWays;

        void ReadPairs(IList<Customer> customers)
        {
            pairs = new List<CustomerPair>();
            pairPlans = new List<MergePlan>();
            try
            {
                if (demoCustomers != null)
                {
                    CustomerLook look = SameDemo.Look();
                    pairs = CustomerMatch.Duplicates(customers, look, null);
                    foreach (CustomerPair p in pairs) pairPlans.Add(CustomerMerge.Plan(p.A, p.B, SameDemo.Kept(p.A.Name, false), SameDemo.Kept(p.B.Name, false), look));
                    return;
                }
                if (Demoing) return;
                pairs = SameCustomerUi.Pairs(CustomerUi.Book);
                for (int i = 0; i < pairs.Count && i < SameCustomerLines.MaxLines; i++) pairPlans.Add(SameCustomerUi.PlanFor(pairs[i]));
            }
            catch (Exception) { pairs = new List<CustomerPair>(); pairPlans = new List<MergePlan>(); }
        }

        // The customers whose TrackVice package for task sequences is older than this TrackVice, with the version in it.
        Dictionary<string, string> tsOlder = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        int tsReq;

        // Looks at the TrackVice.exe in the source folder of each customer's package, away from the window: a share can be
        // slow or gone. Only the file is read. No SMS Provider is asked, and a customer without a folder of its own is left out.
        void ReadTsPackages(IList<Customer> customers)
        {
            Customer now = CustomerUi.Book.Current;
            string server = Prefs.Get("SccmServer", ""), saved = Prefs.Get("TsAgentSource", "");
            List<KeyValuePair<string, string>> look = new List<KeyValuePair<string, string>>();
            foreach (Customer c in customers)
            {
                bool inUse = now != null && string.Equals(now.Name, c.Name, StringComparison.OrdinalIgnoreCase);
                string src = TsPackageCheck.CardSource(CustomerWaysUi.Find(c.Name), inUse, server, saved);
                if (src.Length > 0) look.Add(new KeyValuePair<string, string>(c.Name, src));
            }
            int mine = ++tsReq;
            if (look.Count == 0) { tsOlder.Clear(); return; }
            string running = Program.Version;
            ThreadPool.QueueUserWorkItem(delegate
            {
                Dictionary<string, string> found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (KeyValuePair<string, string> k in look)
                {
                    string src = k.Value, old = null;
                    Exception err;
                    // A share that does not answer is given up after a while; the card then says nothing.
                    if (!Guard.Run(delegate { old = TsPackageCheck.Older(src, null, new FileSys(Program.Location), running); }, TimeSpan.FromSeconds(15), out err) || err != null) continue;
                    if (old != null) found[k.Key] = old;
                }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        Safe.Run(delegate
                        {
                            if (mine != tsReq || !active || IsDisposed) return;
                            bool same = found.Count == tsOlder.Count;
                            foreach (KeyValuePair<string, string> k in found)
                            {
                                string was;
                                if (!tsOlder.TryGetValue(k.Key, out was) || was != k.Value) same = false;
                            }
                            if (same) return;
                            tsOlder = found;
                            Rebuild(false);
                        });
                    });
                }
                catch (Exception) { }
            });
        }

        bool listsReading;
        int listsReq;

        // Reads the device lists of the range, as the Devices page does (the cache reads a list again only after its
        // cadence), then builds the cards again.
        void ReadLists(RangeListCache lists, TimeRange range)
        {
            if (listsReading || Ctx == null || Ctx.Sources == null) return;
            // At most once a minute, also when a list could not be read, so a failing source is not asked in a loop.
            if (range.Id == listsRange && DateTime.UtcNow - listsAt < TimeSpan.FromSeconds(60)) return;
            List<IOverviewSource> sources = Ctx.Sources();
            int req = ++listsReq;
            listsReading = true;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                try { lists.Read(sources, range, DateTime.UtcNow, false); }
                catch (Exception) { }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        Safe.Run(delegate
                        {
                            listsReading = false;
                            listsAt = DateTime.UtcNow;
                            listsRange = range.Id;
                            if (req == listsReq && active && !IsDisposed) Rebuild(false);
                        });
                    });
                }
                catch (Exception) { listsReading = false; }
            });
        }

        DateTime listsAt = DateTime.MinValue;
        string listsRange;

        void SetHead()
        {
            head.Height = head.Measure(Width);
            head.PerformLayout();
        }

        void Show(List<CustomerCard> cards, IList<Customer> customers)
        {
            laying = true;
            int kept = -scroll.AutoScrollPosition.Y;
            scroll.SuspendLayout();
            foreach (CustomerCardView v in views) { scroll.Controls.Remove(v); v.Dispose(); }
            views.Clear();
            foreach (CustomerCard c in cards)
            {
                CustomerCardView v = new CustomerCardView(c);
                string t;
                if (checkedAt.TryGetValue(c.Name, out t)) v.CheckedText = t;
                v.Acted = Acted;
                if (Theme != null) v.ApplyTheme(Theme);
                views.Add(v);
                scroll.Controls.Add(v);
            }
            if (cards.Count == 0)
            {
                if (empty == null)
                {
                    empty = new Label();
                    empty.AutoSize = false;
                    empty.Font = Fonts.Ui;
                    empty.Text = "No customers yet. Choose Set up a customer to add the first one.";
                    empty.TextAlign = ContentAlignment.MiddleLeft;
                    empty.AccessibleName = "No customers yet";
                    if (Theme != null) { empty.BackColor = Theme.Bg; empty.ForeColor = Theme.Text2; }
                }
                if (!scroll.Controls.Contains(empty)) scroll.Controls.Add(empty);
            }
            else if (empty != null) scroll.Controls.Remove(empty);
            scroll.ResumeLayout(false);
            laying = false;
            LayoutCards();
            // Taking the old cards out can move the page to the top.
            if (kept > 0 && -scroll.AutoScrollPosition.Y != kept) scroll.AutoScrollPosition = new Point(0, kept);
            ApplyHighlight(false);
        }

        void ApplyHighlight(bool scrollTo)
        {
            foreach (CustomerCardView v in views)
            {
                bool on = highlight != null && string.Equals(v.Card.Name, highlight, StringComparison.OrdinalIgnoreCase);
                if (v.Highlight != on) { v.Highlight = on; v.Invalidate(); }
                if (on && scrollTo) scroll.ScrollControlIntoView(v);
            }
        }

        // One column when the window is narrow, two when it is wide.
        void LayoutCards()
        {
            if (laying || scroll.Width <= 0) return;
            int margin = Dpi.S(32), gap = Dpi.S(16);
            int avail = scroll.ClientSize.Width - margin * 2;
            if (avail < Dpi.S(240)) avail = Dpi.S(240);
            if (empty != null && scroll.Controls.Contains(empty))
            {
                empty.SetBounds(margin, Dpi.S(8), avail, Dpi.S(40));
                scroll.AutoScrollMinSize = Size.Empty;
                return;
            }
            int cols = avail >= Dpi.S(900) ? 2 : 1;
            int w = (avail - gap * (cols - 1)) / cols;
            // Placed where the page is scrolled to, so a refresh does not move it.
            int off = scroll.AutoScrollPosition.Y;
            int top = Dpi.S(4) + off;
            scroll.SuspendLayout();
            for (int i = 0; i < views.Count; i += cols)
            {
                // The cards of a row are as high as the highest.
                int h = 0;
                for (int j = i; j < Math.Min(views.Count, i + cols); j++) h = Math.Max(h, views[j].Measure(w));
                for (int j = i; j < Math.Min(views.Count, i + cols); j++)
                    views[j].SetBounds(margin + (j - i) * (w + gap), top, w, h);
                top += h + gap;
            }
            scroll.ResumeLayout(false);
            scroll.AutoScrollMinSize = new Size(0, top - off + Dpi.S(24));
            foreach (CustomerCardView v in views) v.PerformLayout();
        }

        // ---------- actions ----------

        CustomerCardView Find(string name)
        {
            foreach (CustomerCardView v in views) if (v.Card.Name == name) return v;
            return null;
        }

        Customer BookCustomer(string name)
        {
            foreach (Customer c in Customers()) if (string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)) return c;
            return null;
        }

        // A window was closed: the cards are made again from the book and what is known.
        void Done(Action open)
        {
            if (Demoing) { if (host.Status != null) host.Status("These are made-up customers. Nothing opens."); return; }
            open();
            if (active) Rebuild(true);
        }

        void Acted(CustomerCardView v, string act)
        {
            Customer c = BookCustomer(v.Card.Name);
            if (c == null) return;
            if (act == CustomerCardView.ActMore) { ShowMore(v, c); return; }
            if (act == CustomerCardView.ActCheck) { Done(delegate { host.Check(c); NoteChecked(c.Name); }); return; }
            if (act == CustomerCardView.ActKeep) { Done(delegate { host.KeepData(c); }); return; }
            if (act == CustomerCardView.ActTs) { if (host.TsAgent != null) Done(delegate { host.TsAgent(c); }); return; }
            switch (v.Card.Action)
            {
                case CardAction.Publish: Done(delegate { host.PublishUpdate(); }); break;
                case CardAction.NewLinks:
                case CardAction.OpenLive:
                case CardAction.SetUpLive: Done(delegate { host.LiveView(c); }); break;
                case CardAction.OpenShare: Done(delegate { host.OpenShare(c); }); break;
                case CardAction.Edit: Done(delegate { host.Edit(c); }); break;
                case CardAction.AddIntune: AddWay(c, SetupWays.Intune); break;
                case CardAction.AddTs: AddWay(c, SetupWays.TaskSequence); break;
                case CardAction.AddAgent: if (host.AddAgent != null) Done(delegate { host.AddAgent(c); }); break;
            }
        }

        void AddWay(Customer c, string way)
        {
            if (host.AddWay != null) Done(delegate { host.AddWay(c, way); });
        }

        CheckLevel NoteChecked(string name)
        {
            CheckLevel l = host.LastCheck != null ? host.LastCheck() : CheckLevel.Unknown;
            checkedAt[name] = CustomerCards.CheckedText(l, DateTime.Now);
            return l;
        }

        // Check my setup for every customer, one after another. Each window is the one Check my setup opens.
        void CheckAll()
        {
            if (Demoing) { if (host.Status != null) host.Status("These are made-up customers. Nothing opens."); return; }
            List<Customer> list = new List<Customer>();
            foreach (CustomerCardView v in views)
            {
                Customer c = BookCustomer(v.Card.Name);
                if (c != null) list.Add(c);
            }
            List<CheckLevel> levels = new List<CheckLevel>();
            foreach (Customer c in list)
            {
                if (!active) break;
                host.Check(c);
                levels.Add(NoteChecked(c.Name));
            }
            if (levels.Count > 0 && host.Status != null) host.Status(CustomerCards.CheckSummary(levels));
            if (active) Rebuild(true);
        }

        void ShowMore(CustomerCardView v, Customer c)
        {
            if (menu != null) menu.Dispose();
            menu = Menus.New(Theme ?? Theme.Light());
            Menus.Add(menu, "Edit\u2026", delegate { Done(delegate { host.Edit(c); }); });
            if (host.HasCode != null && host.HasCode(c.Name))
                Menus.Add(menu, "Customer code\u2026", delegate { Done(delegate { host.CustomerCode(c); }); });
            // The ways its devices do not have yet, as on its row in Manage customers and in Check my setup.
            Func<Customer, bool> can = CanAddWay();
            if (host.AddWay != null && v.Card.HasStorage && can != null && can(c))
            {
                Func<Customer, CustomerWay> wayOf = WayOf();
                CustomerWay way = wayOf != null ? wayOf(c) : null;
                if (!CustomerWays.HasIntune(way) && v.Card.Action != CardAction.AddIntune) Menus.Add(menu, CustomerCards.AddIntuneText + "\u2026", delegate { AddWay(c, SetupWays.Intune); });
                if (!CustomerWays.HasTs(way) && v.Card.Action != CardAction.AddTs) Menus.Add(menu, CustomerCards.AddTsText + "\u2026", delegate { AddWay(c, SetupWays.TaskSequence); });
            }
            Menus.Separator(menu);
            // What the classic Customers menu has and the card's own buttons do not show.
            CustomerCard card = v.Card;
            bool code = Demoing ? !card.IsShare : host.HasCode != null && host.HasCode(c.Name);
            if (host.TsAgent != null && TsAgentTarget.CanHave(c, code))
                Menus.Add(menu, TsAgentWords.Menu, delegate { Done(delegate { host.TsAgent(c); }); });
            if (card.Action != CardAction.Publish)
                Menus.Add(menu, "Update the agents\u2026", delegate { Done(delegate { host.PublishUpdate(); }); });
            if (Features.LiveView && card.HasStorage && !card.IsShare && card.Action != CardAction.OpenLive && card.Action != CardAction.SetUpLive && card.Action != CardAction.NewLinks)
                Menus.Add(menu, "Live view\u2026", delegate { Done(delegate { host.LiveView(c); }); });
            if (card.IsShare && card.Action != CardAction.OpenShare) Menus.Add(menu, "Open share", delegate { Done(delegate { host.OpenShare(c); }); });
            Menus.Separator(menu);
            if (host.CleanUp != null) Menus.Add(menu, CleanUpTexts.CleanUp + "\u2026", delegate { Done(delegate { host.CleanUp(c); }); });
            if (host.HideDevices != null) Menus.Add(menu, CleanUpTexts.Hide + "\u2026", delegate { Done(delegate { host.HideDevices(c); }); });
            if (host.ShowHidden != null)
            {
                int hidden = HiddenDevices.Shared.Count(c.Name);
                Menus.Add(menu, CleanUpTexts.Hidden + (hidden > 0 ? " (" + hidden + ")" : "") + "\u2026", delegate { Done(delegate { host.ShowHidden(c); }); });
            }
            Menus.Separator(menu);
            Menus.Add(menu, "Remove\u2026", delegate { Done(delegate { host.Remove(c); }); });
            Control b = v.MoreButton;
            menu.Show(b, new Point(0, b.Height));
        }

        // The saved live view links of each customer, read on another thread (they are kept on this PC, encrypted).
        // The cards are built again when the soonest end changed.
        void ReadLinks(IList<Customer> customers)
        {
            int mine = ++req;
            List<string> names = new List<string>();
            foreach (Customer c in customers) names.Add(c.Name);
            ThreadPool.QueueUserWorkItem(delegate
            {
                Dictionary<string, DateTime> ends = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
                DateTime now = DateTime.UtcNow;
                foreach (string n in names)
                {
                    try
                    {
                        DateTime? e = CustomerCards.SoonestEnd(LiveViewLinks.Load(YourStorageUi.Secrets, n), now);
                        if (e.HasValue) ends[n] = e.Value;
                    }
                    catch (Exception) { }
                }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (mine != req || !active || IsDisposed) return;
                        if (SameEnds(ends, linkEnds)) return;
                        linkEnds = ends;
                        Rebuild(false);
                    });
                }
                catch (Exception) { }
            });
        }

        static bool SameEnds(Dictionary<string, DateTime> a, Dictionary<string, DateTime> b)
        {
            if (a.Count != b.Count) return false;
            foreach (KeyValuePair<string, DateTime> kv in a)
            {
                DateTime o;
                if (!b.TryGetValue(kv.Key, out o) || o != kv.Value) return false;
            }
            return true;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && menu != null) menu.Dispose();
            base.Dispose(disposing);
        }
    }

    public sealed partial class MainForm
    {
        IShellPage MakeCustomersPage()
        {
            V3CustomersHost h = new V3CustomersHost();
            h.Theme = delegate { return theme; };
            h.Status = delegate (string s) { Status(s); };
            h.Check = delegate (Customer c) { OpenSetupCheck(c); };
            h.LastCheck = delegate { return lastSetupCheck; };
            h.KeepData = delegate (Customer c) { OpenKeepData(c); };
            h.LiveView = delegate (Customer c) { OpenLiveView(c); };
            h.PublishUpdate = delegate { using (PublishDialog p = PublishDialog.ForCustomer(theme)) p.ShowDialog(this); };
            h.AddCustomer = delegate { OpenAddCustomer(false); UpdateSetupBar(); };
            h.ManageCustomers = delegate { V3ManageCustomers(); };
            h.Edit = delegate (Customer c) { V3EditCustomer(c); };
            h.CustomerCode = delegate (Customer c) { CustomerCodeDialog.Open(this, theme, c); };
            h.HasCode = delegate (string name) { return CustomerCodeDialog.Has(name); };
            h.Remove = delegate (Customer c) { using (RemoveCustomerDialog d = new RemoveCustomerDialog(theme, c, CustomerUi.Book, YourStorageUi.Web, YourStorageUi.Secrets, false)) d.ShowDialog(this); };
            h.OpenShare = delegate (Customer c) { V3OpenShare(c); };
            h.TsAgent = delegate (Customer c) { OpenTsAgent(c); };
            h.AddAgent = delegate (Customer c) { OpenAddAgent(c); };
            h.AddWay = delegate (Customer c, string way) { OpenSetupWizard(c, way); };
            h.Ways = delegate { return CustomerWaysUi.Load(); };
            h.CanAddWay = delegate (Customer c) { return CustomerWaysUi.CanAdd(c, YourStorageUi.Secrets); };
            h.SameCustomers = delegate (CustomerPair p) { OpenSameCustomers(p); };
            h.CleanUp = delegate (Customer c) { OpenCleanUp(c, CleanMode.Clean); };
            h.HideDevices = delegate (Customer c) { OpenCleanUp(c, CleanMode.Hide); };
            h.ShowHidden = delegate (Customer c) { OpenHiddenDevices(c); };
            return new V3CustomersPage(h);
        }

        // The Customers window of the classic layout, and what it asked for when it closed.
        void V3ManageCustomers()
        {
            bool setup;
            Customer check, add;
            string way;
            Customer clean; CleanMode cleanMode;
                    using (CustomersPage p = new CustomersPage(theme, CustomerUi.Book)) { p.ShowDialog(this); setup = p.SetupChosen; check = p.CheckChosen; add = p.AddChosen; way = p.AddWay; clean = p.CleanChosen; cleanMode = p.CleanChosenMode; }
            if (setup) OpenSetupWizard();
            else if (add != null) OpenSetupWizard(add, way);
            else if (check != null) OpenSetupCheck(check);
                    else if (clean != null) OpenCleanUp(clean, cleanMode);
        }

        // Edit with the same window and the same saving as Customers > Edit.
        void V3EditCustomer(Customer c)
        {
            CustomerBook book = CustomerUi.Book;
            using (CustomerEditor d = new CustomerEditor(theme, book, c))
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                Customer inUse = book.Current;
                Customer before = inUse == null ? null : inUse.Copy();
                string old = c.Name;
                book.Update(old, d.Result);
                string now = d.Result.Name.Trim();
                if (!string.Equals(old, now, StringComparison.Ordinal)) CustomerWaysUi.Rename(old, now);
                book.Save();
                CustomerUi.Edited(before);
                Status(string.Equals(old, now, StringComparison.Ordinal) ? "Saved " + old + "." : "Renamed " + old + " to " + now + " and saved it.");
            }
        }

        // The folder of a task sequence customer, in Explorer.
        void V3OpenShare(Customer c)
        {
            string arg = LaunchGuard.ExplorerArgument(c.AgentLocation);
            if (arg == null || !CustomerCards.IsShare(c)) { Status("TrackVice cannot open this location."); return; }
            try { Process.Start(LaunchGuard.ExplorerPath, arg); }
            catch (Exception) { Status("TrackVice cannot open this location."); }
        }
    }
}
