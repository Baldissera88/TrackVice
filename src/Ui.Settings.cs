namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Drawing;
    using System.IO;
    using System.Runtime.InteropServices;
    using System.Windows.Forms;

    public sealed class PrefsSettingStore : ISettingStore
    {
        public string Get(string name) { return Prefs.Get(name, null); }
        public void Set(string name, string value) { Prefs.Set(name, value); }
    }

    // The subjects on the left of Settings. When the window is narrow, only their icons or first letters show.
    public sealed class SubjectList : FlatControl
    {
        readonly SettingPage[] pages;
        readonly string[] glyphs;
        readonly HashSet<string> changed = new HashSet<string>();
        readonly ToolTip tip = new ToolTip();
        string selected;
        int hot = -1;
        bool compact;
        public event EventHandler Picked;

        public SubjectList(SettingPage[] pages, string[] glyphs)
        {
            this.pages = pages;
            this.glyphs = glyphs;
            TabStop = true;
            Cursor = Cursors.Hand;
        }

        public string Selected
        {
            get { return selected; }
            set { selected = value; Invalidate(); }
        }

        public bool Compact
        {
            get { return compact; }
            set { if (compact == value) return; compact = value; Invalidate(); }
        }

        public void SetChanged(ICollection<string> ids)
        {
            changed.Clear();
            foreach (string id in ids) changed.Add(id);
            Invalidate();
        }

        int RowH
        {
            get { return Dpi.S(38); }
        }

        Rectangle RowRect(int i)
        {
            return new Rectangle(Dpi.S(8), Dpi.S(6) + i * RowH, Math.Max(0, Width - Dpi.S(17)), RowH - Dpi.S(4));
        }

        int IndexAt(Point p)
        {
            for (int i = 0; i < pages.Length; i++) if (RowRect(i).Contains(p)) return i;
            return -1;
        }

        int SelectedIndex
        {
            get
            {
                for (int i = 0; i < pages.Length; i++) if (pages[i].Id == selected) return i;
                return -1;
            }
        }

        void Pick(int i)
        {
            if (i < 0 || i >= pages.Length) return;
            selected = pages[i].Id;
            Invalidate();
            if (Picked != null) Picked(this, EventArgs.Empty);
        }

        // A screen reader hears the subjects as a list, the open one selected, also when only icons show.
        protected override AccessibleObject CreateAccessibilityInstance()
        {
            PaintedAccessible a = new PaintedAccessible(this, AccessibleRole.List);
            a.Count = delegate { return pages.Length; };
            a.ItemName = delegate (int i) { return pages[i].Title; };
            a.ItemBounds = RowRect;
            a.ItemSelected = delegate (int i) { return pages[i].Id == selected; };
            a.Pick = Pick;
            a.ValueText = delegate { int i = SelectedIndex; return i >= 0 ? pages[i].Title : ""; };
            return a;
        }

        static string Initials(string title)
        {
            string t = title.Replace("/", " ").Trim();
            string[] w = t.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (w.Length >= 2 && char.IsUpper(w[1][0])) return w[0].Substring(0, 1) + w[1].Substring(0, 1);
            return t.Length >= 2 ? t.Substring(0, 2) : t;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(T.Bg);
            using (Pen p = new Pen(T.Divider)) g.DrawLine(p, Width - 1, 0, Width - 1, Height);
            bool icons = Fonts.Icons != null;
            for (int i = 0; i < pages.Length; i++)
            {
                Rectangle r = RowRect(i);
                bool sel = pages[i].Id == selected;
                if (sel)
                {
                    Shapes.Fill(g, r, Dpi.S(8), Theme.Mix(T.Bg, T.Accent, T.IsDark ? 0.22f : 0.13f));
                    Shapes.Fill(g, new RectangleF(r.X, r.Y + Dpi.S(9), Dpi.S(3), r.Height - Dpi.S(18)), 1.5f, T.Accent);
                }
                else if (i == hot) Shapes.Fill(g, r, Dpi.S(8), T.Hover);
                Color fg = sel ? T.Text : T.Text2;
                Font f = sel ? Fonts.UiSemibold : Fonts.Ui;
                if (compact)
                {
                    if (icons) Draw.Glyph(g, glyphs[i], r, sel ? T.Accent : fg);
                    else Draw.Text(g, Initials(pages[i].Title), f, r, sel ? T.Accent : fg, Draw.Line | TextFormatFlags.HorizontalCenter);
                }
                else
                {
                    int x = r.X + Dpi.S(14);
                    if (icons)
                    {
                        Draw.Glyph(g, glyphs[i], new Rectangle(x - Dpi.S(2), r.Y, Dpi.S(20), r.Height), sel ? T.Accent : fg);
                        x += Dpi.S(28);
                    }
                    Draw.Text(g, pages[i].Title, f, new Rectangle(x, r.Y, r.Right - x - Dpi.S(20), r.Height), fg, Draw.Line);
                }
                if (changed.Contains(pages[i].Id))
                {
                    int d = Dpi.S(6);
                    float cx = compact ? r.Right - Dpi.S(8) - d : r.Right - Dpi.S(10) - d;
                    float cy = compact ? r.Y + Dpi.S(6) : r.Y + (r.Height - d) / 2f;
                    Shapes.Fill(g, new RectangleF(cx, cy, d, d), d / 2f, T.Accent);
                }
            }
            int si = SelectedIndex;
            if (Focused && ShowFocusCues && si >= 0) Shapes.Stroke(g, RowRect(si), Dpi.S(8), T.Text, 2f);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = IndexAt(e.Location);
            if (i != hot)
            {
                hot = i;
                Invalidate();
                tip.SetToolTip(this, compact && i >= 0 ? pages[i].Title : null);
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hot = -1;
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            Pick(IndexAt(e.Location));
            base.OnMouseClick(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys k = keyData & Keys.KeyCode;
            return k == Keys.Up || k == Keys.Down || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            int si = SelectedIndex;
            if (e.KeyCode == Keys.Up) { Pick(si <= 0 ? 0 : si - 1); e.Handled = true; }
            else if (e.KeyCode == Keys.Down) { Pick(Math.Min(pages.Length - 1, si + 1)); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void Dispose(bool disposing)
        {
            if (disposing) tip.Dispose();
            base.Dispose(disposing);
        }
    }

    // "Locked by policy" beside the title of a row, in the new layout only. It is a small control on the row; the row's
    // own text and marks are not changed.
    sealed class LockChip : Control, IThemed
    {
        public const string Words = "Locked by policy";
        readonly SettingRow row;
        Theme theme = Theme.Light();

        public LockChip(SettingRow row)
        {
            this.row = row;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            AccessibleName = Words;
            AccessibleRole = AccessibleRole.StaticText;
            Size = new Size(Draw.Measure(Words, Fonts.Small).Width + Dpi.S(18), Fonts.Small.Height + Dpi.S(6));
            row.Layout += delegate { Place(); };
        }

        public void ApplyTheme(Theme t)
        {
            theme = t;
            Invalidate();
        }

        // After the title (and the changed mark), on the title line of the row.
        public void Place()
        {
            if (row.IsDisposed || row.Width <= 0) return;
            int tx = Fonts.Icons != null && !string.IsNullOrEmpty(row.Glyph) ? Dpi.S(56) : Dpi.S(20);
            bool under = row.Accessory != null && NarrowFit.AccessoryUnder(row.Width - tx, row.Accessory.Width + Dpi.S(32), row.WrapAccessory, Dpi.S(SettingRow.MinTextWidth));
            int right = under ? Dpi.S(16) : row.Accessory != null ? row.Accessory.Width + Dpi.S(32) : Dpi.S(16);
            int tw = Math.Max(Dpi.S(80), row.Width - tx - right);
            Font df = row.MonoDesc ? Fonts.MonoSmall : Fonts.Small;
            int dh = string.IsNullOrEmpty(row.Desc) ? 0 : Draw.WrapHeight(row.Desc, df, tw);
            int mh = 0;
            if (!string.IsNullOrEmpty(row.More))
            {
                mh = Dpi.S(2) + Fonts.Small.Height;
                if (row.Expanded) mh += Dpi.S(4) + Draw.WrapHeight(row.More, Fonts.Small, tw);
            }
            int th = Fonts.Ui.Height;
            int block = th + (dh > 0 ? Dpi.S(2) + dh : 0) + mh;
            int y = under ? Dpi.S(14) : (row.Height - block) / 2;
            int x = tx + Math.Min(tw - Width, Draw.Measure(row.Title, Fonts.Ui).Width + Dpi.S(8));
            if (row.Marked) x += Dpi.S(7) + Dpi.S(8);
            Location = new Point(Math.Max(tx, x), y + (th - Height) / 2);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(theme.Card);
            Shapes.Fill(g, new RectangleF(0, 0, Width - 1, Height - 1), Height / 2f, theme.Divider);
            Draw.Text(g, Words, Fonts.Small, new Rectangle(0, 0, Width, Height), theme.Text2, Draw.Line | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    // The top of a Settings page: its subject, what it holds, and Reset.
    sealed class SettingsHeader : Panel, IThemed, IMeasured
    {
        Theme theme = Theme.Light();
        public string Title, Summary, Note;
        // Draws the changed mark before the note, so the note explains it.
        public bool NoteMark;
        public readonly FlatButton Reset = new FlatButton("Reset", null);

        public SettingsHeader(string title, string summary)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Title = title;
            Summary = summary;
            Reset.Compact = true;
            Reset.AutoWidth();
            Reset.Width += Dpi.S(8);
            Controls.Add(Reset);
        }

        int TextW(int width)
        {
            return Math.Max(Dpi.S(80), width - (Reset.Visible ? Reset.Width + Dpi.S(16) : 0));
        }

        int MarkW
        {
            get { return NoteMark ? Dpi.S(14) : 0; }
        }

        public int Measure(int width)
        {
            int tw = TextW(width);
            int h = Dpi.S(8) + Fonts.Title.Height + Dpi.S(4) + Draw.WrapHeight(Summary, Fonts.Ui, tw);
            if (!string.IsNullOrEmpty(Note)) h += Dpi.S(6) + Draw.WrapHeight(Note, Fonts.Small, tw - MarkW);
            return h + Dpi.S(8);
        }

        public void ApplyTheme(Theme t)
        {
            theme = t;
            BackColor = t.Bg;
            Reset.ApplyTheme(t);
            Invalidate();
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            Reset.Location = new Point(Width - Reset.Width, Dpi.S(8));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(theme.Bg);
            int tw = TextW(Width);
            int y = Dpi.S(8);
            Draw.Text(g, Title, Fonts.Title, new Rectangle(Dpi.S(2), y, tw, Fonts.Title.Height + 2), theme.Text, Draw.Line);
            y += Fonts.Title.Height + Dpi.S(4);
            int sh = Draw.WrapHeight(Summary, Fonts.Ui, tw);
            Draw.Text(g, Summary, Fonts.Ui, new Rectangle(Dpi.S(2), y, tw, sh + 2), theme.Text2, Draw.Wrap);
            y += sh;
            if (string.IsNullOrEmpty(Note)) return;
            y += Dpi.S(6);
            if (NoteMark)
            {
                int d = Dpi.S(7);
                Shapes.Fill(g, new RectangleF(Dpi.S(3), y + (Fonts.Small.Height - d) / 2f, d, d), d / 2f, theme.Accent);
            }
            int nh = Draw.WrapHeight(Note, Fonts.Small, tw - MarkW);
            Draw.Text(g, Note, Fonts.Small, new Rectangle(Dpi.S(2) + MarkW, y, tw - MarkW, nh + 2), theme.Text3, Draw.Wrap);
        }
    }

    // Settings: a list of subjects on the left, one page on the right, and a search box over all of them.
    public sealed partial class SettingsDialog : PageForm
    {
        public event EventHandler ThemeChanged, IntervalChanged, StuckChanged, LayoutChanged, SidebarChanged;
        // The row size of the Watch list changed (Settings > Appearance).
        public event EventHandler RowsChanged;
        // A subject was shown. The Settings page of the new layout keeps it in its navigation state.
        public event EventHandler PageShown;
        // A setting that changes what is read was changed, so a live session should read the device again.
        public bool ReadAgain, RestartRequested;
        // Off for screenshots, so the subject shown is not saved.
        public static bool RememberPage = true;

        static readonly string[] PageGlyphs = { Glyphs2.Settings, Glyphs.Theme, Glyphs2.Device, Glyphs2.Apps, Glyphs2.Sync, Glyphs2.Code, Glyphs2.Folder, Glyphs.Log, Glyphs2.Reset, Glyphs.Shield };

        readonly ISettingStore store = new PrefsSettingStore();
        readonly SubjectList subjects;
        readonly Panel head = new Panel();
        readonly TextBox search = new TextBox();
        readonly Dictionary<string, List<Control>> built = new Dictionary<string, List<Control>>();
        readonly Dictionary<string, SettingsHeader> headers = new Dictionary<string, SettingsHeader>();
        // Each setting's row, and the card in the column that holds it.
        readonly Dictionary<string, SettingRow> rows = new Dictionary<string, SettingRow>();
        readonly Dictionary<string, Control> cards = new Dictionary<string, Control>();
        readonly List<Control> results = new List<Control>();
        // The settings a policy sets, read once when Settings opens.
        readonly Dictionary<string, PolicyLock> locks = new Dictionary<string, PolicyLock>();
        readonly FlatButton changedButton = new FlatButton("Changed", null);
        bool showingChanged;
        // Embedded only: the "Locked by policy" chips, by row.
        readonly Dictionary<SettingRow, LockChip> chips = new Dictionary<SettingRow, LockChip>();
        string current;
        SettingRow lit;
        Control pendingScroll;
        bool quiet;
        SettingRow logViceRow, customersRow, codeRow, signRow;
        TextBox client, tenant, server, site;
        readonly DownloadSettingsUi downloadUi = new DownloadSettingsUi();

        public SettingsDialog(Theme t) : this(t, null)
        {
        }

        public SettingsDialog(Theme t, string page) : base("TrackVice settings", t)
        {
            subjects = new SubjectList(SettingsCatalog.Pages, PageGlyphs);
            subjects.AccessibleName = "Settings subjects";
            subjects.Dock = DockStyle.Left;
            subjects.Width = Dpi.S(224);
            subjects.ApplyTheme(t);
            subjects.Picked += Safe.Wrap(delegate
            {
                quiet = true;
                search.Text = "";
                quiet = false;
                ShowPage(subjects.Selected, null);
            });
            head.Dock = DockStyle.Top;
            head.Height = Dpi.S(52);
            search.BorderStyle = BorderStyle.FixedSingle;
            search.Font = Fonts.Ui;
            try { Draw.Cue(search, "Search settings"); } catch (Exception) { }
            head.Paint += delegate (object s, PaintEventArgs e)
            {
                if (Embedded) Draw.Text(e.Graphics, "Settings", Fonts.Title, new Rectangle(Dpi.S(20), 0, Math.Max(Dpi.S(40), search.Left - Dpi.S(28)), head.Height), theme.Text, Draw.Line);
                else Draw.Text(e.Graphics, SearchLabel, Fonts.Ui, new Rectangle(Dpi.S(16), 0, search.Left - Dpi.S(16), head.Height), theme.Text2, Draw.Line);
            };
            search.Location = new Point(Dpi.S(16) + Draw.Measure(SearchLabel, Fonts.Ui).Width + Dpi.S(12), Dpi.S(14));
            search.TextChanged += Safe.Wrap(delegate { if (!quiet) Searched(); });
            search.KeyDown += delegate (object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter && search.Text.Trim().Length > 0)
                {
                    e.Handled = e.SuppressKeyPress = true;
                    List<SettingDef> hits = Hits(search.Text);
                    if (hits.Count > 0) Open(hits[0]);
                }
                else if (e.KeyCode == Keys.Down) { e.Handled = true; subjects.Focus(); }
            };
            head.Controls.Add(search);
            changedButton.Compact = true;
            changedButton.AutoWidth();
            changedButton.ApplyTheme(t);
            changedButton.Click += Safe.Wrap(delegate { ShowChanged(); });
            head.Controls.Add(changedButton);
            try
            {
                using (LiveRegistry reg = new LiveRegistry())
                    foreach (PolicyLock k in SettingsPolicy.Locks(reg)) locks[k.Policy.Setting] = k;
            }
            catch (Exception) { }
            HandleCreated += delegate
            {
                try { Draw.Cue(search, "Name or description (Ctrl+F)"); } catch (Exception) { }
            };
            Controls.Add(subjects);
            Controls.Add(head);
            Resize += delegate { Fit(); };
            FormClosing += delegate { SaveSccm(); };
            PaintChrome(t);
            Fit();
            ActiveControl = search;
            string first = SettingsCatalog.Page(page) != null ? SettingsCatalog.Page(page).Id : SettingsCatalog.Remembered(Prefs.Get(SettingsCatalog.LastPagePref, null));
            ShowPage(first, null);
        }

        const string SearchLabel = "Search";

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        public string CurrentPage
        {
            get { return current; }
        }

        void PaintChrome(Theme t)
        {
            head.BackColor = t.Bg;
            head.Invalidate();
            search.BackColor = t.Field;
            search.ForeColor = t.Text;
            subjects.ApplyTheme(t);
            changedButton.ApplyTheme(t);
        }

        void ApplyNewTheme(Theme t)
        {
            Retheme(t);
            PaintChrome(t);
            foreach (KeyValuePair<string, List<Control>> p in built)
                foreach (Control c in p.Value) { IThemed th = c as IThemed; if (th != null) th.ApplyTheme(t); }
            if (ThemeChanged != null) ThemeChanged(this, EventArgs.Empty);
        }

        // Narrow windows keep only the icons or first letters of the subjects.
        void Fit()
        {
            bool narrow = ClientSize.Width < Dpi.S(700);
            subjects.Compact = narrow;
            subjects.Width = narrow ? Dpi.S(60) : Dpi.S(224);
            if (Embedded)
            {
                // The search and Changed sit at the right edge, under the title of the page.
                changedButton.Location = new Point(Math.Max(Dpi.S(8), ClientSize.Width - changedButton.Width - Dpi.S(8)), search.Top + (search.Height - changedButton.Height) / 2);
                search.Width = Math.Max(Dpi.S(120), Math.Min(Dpi.S(320), changedButton.Left - Dpi.S(12) - Dpi.S(150)));
                search.Left = Math.Max(Dpi.S(150), changedButton.Left - Dpi.S(12) - search.Width);
                head.Invalidate();
                return;
            }
            search.Width = Math.Max(Dpi.S(120), Math.Min(Dpi.S(380), ClientSize.Width - search.Left - changedButton.Width - Dpi.S(28)));
            changedButton.Location = new Point(search.Right + Dpi.S(12), search.Top + (search.Height - changedButton.Height) / 2);
        }

        // ---------- the Settings page of the new layout (embedded only) ----------

        // After EmbedIn: the page title, the search and Changed at the right, no footer, "Locked by policy" chips.
        public void ApplyEmbeddedLook()
        {
            if (!Embedded) return;
            footer.Visible = false;
            head.Height = Dpi.S(60);
            search.Top = Dpi.S(16);
            Fit();
            foreach (KeyValuePair<string, SettingRow> kv in rows) ChipLocked(kv.Value);
            RefreshMarks();
        }

        // Clears the search box. False when it was already empty.
        public bool ClearSearch()
        {
            if (search.Text.Length == 0) return false;
            search.Text = "";
            return true;
        }

        public void FocusSearch()
        {
            search.Focus();
            search.SelectAll();
        }

        public bool SearchHasText
        {
            get { return search.Text.Length > 0; }
        }

        // The theme changed outside the dialog (the shell, or the page was made again). ThemeChanged is not raised.
        public void Follow(Theme t)
        {
            Retheme(t);
            PaintChrome(t);
            foreach (KeyValuePair<string, List<Control>> p in built)
                foreach (Control c in p.Value) { IThemed th = c as IThemed; if (th != null) th.ApplyTheme(t); }
            foreach (LockChip c in chips.Values) c.ApplyTheme(t);
        }

        void ChipLocked(SettingRow r)
        {
            if (!Embedded || !r.Locked || chips.ContainsKey(r)) return;
            LockChip c = new LockChip(r);
            c.ApplyTheme(theme);
            r.Controls.Add(c);
            chips[r] = c;
            c.Place();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (pendingScroll != null) { ScrollTo(pendingScroll); pendingScroll = null; }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape && search.Text.Length > 0)
            {
                search.Text = "";
                return true;
            }
            if (keyData == (Keys.Control | Keys.F))
            {
                search.Focus();
                search.SelectAll();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        // ---------- pages ----------

        public void ShowPage(string id, string highlight)
        {
            if (SettingsCatalog.Page(id) == null) id = SettingsCatalog.General;
            if (lit != null) { lit.Highlight = false; lit.Invalidate(); lit = null; }
            current = id;
            showingChanged = false;
            changedButton.Checked = false;
            changedButton.Invalidate();
            subjects.Selected = id;
            ClearResults();
            ClearItems();
            foreach (Control c in Built(id)) Add(c);
            RefreshMarks();
            Relayout();
            if (RememberPage) Prefs.Set(SettingsCatalog.LastPagePref, id);
            if (PageShown != null) PageShown(this, EventArgs.Empty);
            SettingRow row;
            Control card;
            if (highlight != null && rows.TryGetValue(highlight, out row) && cards.TryGetValue(highlight, out card))
            {
                row.Highlight = true;
                row.Invalidate();
                lit = row;
                if (Visible) ScrollTo(card);
                else pendingScroll = card;
            }
        }

        List<Control> Built(string id)
        {
            List<Control> l;
            if (built.TryGetValue(id, out l)) return l;
            SettingPage p = SettingsCatalog.Page(id);
            SettingsHeader h = new SettingsHeader(p.Title, p.Summary);
            string page = id;
            h.Reset.Click += Safe.Wrap(delegate { ResetPage(page); });
            headers[id] = h;
            l = new List<Control>();
            l.Add(h);
            switch (id)
            {
                case SettingsCatalog.General: BuildGeneral(l); break;
                case SettingsCatalog.Appearance: BuildAppearance(l); break;
                case SettingsCatalog.ThisDevice: BuildDevice(l); break;
                case SettingsCatalog.Customers: BuildCustomers(l); break;
                case SettingsCatalog.Intune: BuildIntune(l); break;
                case SettingsCatalog.Sccm: BuildSccm(l); break;
                case SettingsCatalog.Storage: BuildStorage(l); break;
                case SettingsCatalog.LogVice: BuildLogVice(l); break;
                case SettingsCatalog.Updates: BuildUpdates(l); break;
                case SettingsCatalog.Data: BuildData(l); break;
            }
            // Rows that other parts of TrackVice make are matched by their title.
            foreach (Control c in l)
            {
                SettingRow r = RowOf(c);
                if (r == null || rows.ContainsValue(r)) continue;
                foreach (SettingDef d in SettingsCatalog.On(id))
                {
                    if ((d.Row ?? d.Title) != r.Title || rows.ContainsKey(d.Id)) continue;
                    rows[d.Id] = r;
                    cards[d.Id] = c;
                    r.WrapAccessory = true;
                    r.MoreToggled += delegate { Relayout(); };
                    if (d.Resettable) { string one = d.Id; r.ResetClicked += Safe.Wrap(delegate { ResetSetting(one); }); }
                    break;
                }
            }
            foreach (SettingDef d in SettingsCatalog.On(id))
            {
                SettingRow r;
                PolicyLock k;
                if (rows.TryGetValue(d.Id, out r) && locks.TryGetValue(d.Id, out k)) { ShowLock(d, r, k); ChipLocked(r); }
            }
            built[id] = l;
            return l;
        }

        // A setting a policy sets: the row says so first, and its control cannot be changed.
        static void ShowLock(SettingDef d, SettingRow r, PolicyLock k)
        {
            string desc = r.Desc ?? "";
            // A row that explains the policy in its own words gets the same words as every other locked row.
            if (desc.IndexOf(k.Policy.Name, StringComparison.Ordinal) >= 0) desc = d.Summary;
            r.Desc = SettingsPolicy.Text(k) + (desc.Length > 0 ? " " + desc : "");
            r.Locked = true;
            if (r.Accessory != null) r.Accessory.Enabled = false;
        }

        static SettingRow RowOf(Control c)
        {
            SettingRow r = c as SettingRow;
            if (r != null) return r;
            foreach (Control k in c.Controls) { r = k as SettingRow; if (r != null) return r; }
            return null;
        }

        // Registers the row of a setting, with its description from the catalog when the row has none.
        SettingRow Bind(string id, SettingRow row)
        {
            SettingDef d = SettingsCatalog.Find(id);
            if (row.Desc == null) row.Desc = d.Summary;
            if (row.More == null) row.More = d.More;
            string at = d.Resettable ? SettingsCatalog.ApplyTextOf(id) : null;
            if (at != null && (row.Desc ?? "").IndexOf(at, StringComparison.Ordinal) < 0) row.Desc = (row.Desc ?? "") + " " + at;
            row.WrapAccessory = true;
            rows[id] = row;
            cards[id] = row;
            row.MoreToggled += delegate { Relayout(); };
            if (d.Resettable) row.ResetClicked += Safe.Wrap(delegate { ResetSetting(id); });
            Watch(row.Accessory);
            return row;
        }

        // The changed marks follow every change of a toggle, a choice or a field.
        void Watch(Control c)
        {
            Toggle tg = c as Toggle;
            if (tg != null) { tg.Changed += delegate { RefreshMarks(); }; return; }
            Segmented sg = c as Segmented;
            if (sg != null) { sg.Changed += delegate { RefreshMarks(); }; return; }
            ThemePicker tp = c as ThemePicker;
            if (tp != null) { tp.Changed += delegate { RefreshMarks(); }; return; }
            TextBox tb = c as TextBox;
            if (tb != null) tb.TextChanged += delegate { RefreshMarks(); };
        }

        void RefreshMarks()
        {
            foreach (SettingDef d in SettingsCatalog.All)
            {
                SettingRow r;
                if (!rows.TryGetValue(d.Id, out r)) continue;
                bool m = d.Changed(store);
                if (m != r.Marked) { r.Marked = m; r.Invalidate(); }
            }
            List<string> pages = new List<string>();
            foreach (SettingPage p in SettingsCatalog.Pages) if (SettingsCatalog.ChangedOn(p.Id, store).Count > 0) pages.Add(p.Id);
            subjects.SetChanged(pages);
            foreach (KeyValuePair<string, SettingsHeader> kv in headers) UpdateHeader(kv.Key, kv.Value);
            foreach (LockChip c in chips.Values) c.Place();
            int n = SettingsCatalog.ChangedAll(store).Count;
            string text = n == 0 ? "Changed" : (Embedded ? "Changed " + n : "Changed (" + n + ")");
            if (changedButton.Text != text)
            {
                changedButton.Text = text;
                changedButton.AutoWidth();
                Fit();
                changedButton.Invalidate();
            }
        }

        void UpdateHeader(string page, SettingsHeader h)
        {
            bool can = SettingsCatalog.Resettable(page);
            int n = SettingsCatalog.ChangedOn(page, store).Count;
            h.Reset.Visible = can;
            h.Reset.Enabled = n > 0;
            h.NoteMark = n > 0;
            if (!can) h.Note = page == SettingsCatalog.Data ? null : "Nothing here is reset. Customers and sign-ins have their own Remove buttons.";
            else if (n > 0) h.Note = "Changed from the default. Reset puts back the defaults of this page.";
            else h.Note = "Every setting here has its default.";
            h.Invalidate();
        }

        void ResetPage(string page)
        {
            List<SettingDef> changed = SettingsCatalog.ChangedOn(page, store);
            if (changed.Count == 0) return;
            List<string> names = new List<string>();
            foreach (SettingDef d in changed) names.Add(d.Title);
            string what = string.Join(", ", names.ToArray());
            if (MessageBox.Show(this, "Put back the default of " + what + "? Customers, sign-ins and Hosted storage are not changed.", "Reset " + SettingsCatalog.Page(page).Title, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            SettingsCatalog.Reset(page, store);
            Changed(changed, delegate { ShowPage(page, null); });
        }

        // Reset beside one changed setting, on its page or in the list of changes.
        void ResetSetting(string id)
        {
            SettingDef d = SettingsCatalog.Find(id);
            if (d == null || !d.Changed(store)) return;
            SettingsCatalog.ResetOne(id, store);
            List<SettingDef> one = new List<SettingDef>();
            one.Add(d);
            bool list = showingChanged;
            string page = current;
            Changed(one, delegate { if (list) ShowChanged(); else ShowPage(page, id); });
        }

        // After Reset or an import: what the changed settings drive is used at once, and their pages are made again
        // so their controls show the new values. What is read from the device is read again when Settings closes.
        void Changed(List<SettingDef> defs, MethodInvoker show)
        {
            bool themeChanged = false, interval = false, stuck = false, layout = false, sidebar = false;
            List<string> pages = new List<string>();
            foreach (SettingDef d in defs)
            {
                if (!pages.Contains(d.Page)) pages.Add(d.Page);
                if (d.Id == "theme") themeChanged = true;
                else if (d.Id == "interval") interval = true;
                else if (d.Id == "stuck") stuck = true;
                else if (d.Id == "layout") layout = true;
                else if (d.Id == "sidebar") sidebar = true;
                if (SettingsCatalog.ReadsAgain(d.Id)) ReadAgain = true;
            }
            // Refresh is used at once, as when it is changed by hand; the timers in use read again on the new cadence.
            RefreshModes.Current = MainForm.ReadRefreshMode();
            List<Control> old = new List<Control>();
            foreach (string page in pages)
            {
                List<Control> was;
                if (!built.TryGetValue(page, out was)) continue;
                built.Remove(page);
                headers.Remove(page);
                foreach (SettingDef d in SettingsCatalog.On(page)) { rows.Remove(d.Id); cards.Remove(d.Id); }
                old.AddRange(was);
            }
            if (interval && IntervalChanged != null) IntervalChanged(this, EventArgs.Empty);
            if (stuck && StuckChanged != null) StuckChanged(this, EventArgs.Empty);
            if (sidebar && SidebarChanged != null) SidebarChanged(this, EventArgs.Empty);
            // An imported or reset layout is used as a picked one: at once on the Settings page, when the dialog closes
            // in classic. A policy keeps its layout.
            if (layout && !locks.ContainsKey("layout"))
            {
                LayoutPicked = LayoutChoice.Picked(LayoutNow, store.Get(LayoutChoice.PrefKey));
                if (LayoutChanged != null) LayoutChanged(this, EventArgs.Empty);
            }
            show();
            if (themeChanged) ApplyNewTheme(Theme.Named(Theme.SavedName()));
            foreach (Control c in old) c.Dispose();
            List<SettingRow> gone = new List<SettingRow>();
            foreach (KeyValuePair<SettingRow, LockChip> kv in chips) if (kv.Key.IsDisposed) gone.Add(kv.Key);
            foreach (SettingRow r in gone) chips.Remove(r);
        }

        // ---------- changed from the defaults ----------

        // Every setting that is not at its default, on one page, with its value, the default and Reset.
        void ShowChanged()
        {
            if (lit != null) { lit.Highlight = false; lit.Invalidate(); lit = null; }
            quiet = true;
            search.Text = "";
            quiet = false;
            subjects.Selected = null;
            ClearResults();
            ClearItems();
            showingChanged = true;
            changedButton.Checked = true;
            changedButton.Invalidate();
            List<SettingDef> changed = SettingsCatalog.ChangedAll(store);
            SettingsHeader h = new SettingsHeader("Changed from the defaults", changed.Count == 0
                ? "Every setting has its default."
                : (changed.Count == 1 ? "1 setting is" : changed.Count + " settings are") + " not at the default. Reset puts back the default of one; Show opens its page.");
            h.Reset.Visible = false;
            results.Add(h);
            foreach (SettingDef d in changed)
            {
                SettingDef one = d;
                SettingPage p = SettingsCatalog.Page(d.Page);
                FlatButton show = SmallButton("Show", delegate { Open(one); });
                FlatButton reset = SmallButton("Reset", delegate { ResetSetting(one.Id); });
                PolicyLock k;
                bool locked = locks.TryGetValue(d.Id, out k);
                reset.Enabled = !locked;
                string desc = p.Title + ". Now: " + SettingValues.Now(d, store) + ". Default: " + SettingValues.Default(d) + ".";
                if (locked) desc = SettingsPolicy.Text(k) + " " + desc + " Your own value is used when the policy is removed.";
                SettingRow r = new SettingRow(PageGlyphs[Array.IndexOf(SettingsCatalog.Pages, p)], d.Title, desc, new ButtonStrip(show, reset));
                r.Marked = true;
                r.Locked = locked;
                r.WrapAccessory = true;
                r.ApplyTheme(theme);
                results.Add(r);
            }
            foreach (Control c in results) Add(c);
            Relayout();
        }

        // ---------- search ----------

        // Hosted storage is not on this PC: its rows are not found either.
        static bool HostedHere()
        {
            return YourStorageUi.Load() != null || Features.HostedOffered(false) || YourStorageUi.Demo;
        }

        static List<SettingDef> Hits(string text)
        {
            List<SettingDef> all = SettingsCatalog.Search(text);
            if (HostedHere()) return all;
            List<SettingDef> keep = new List<SettingDef>();
            foreach (SettingDef d in all) if (!SettingsCatalog.IsHostedOnly(d.Id)) keep.Add(d);
            return keep;
        }

        void Searched()
        {
            string text = search.Text.Trim();
            if (text.Length == 0) { ShowPage(current, null); return; }
            if (lit != null) { lit.Highlight = false; lit.Invalidate(); lit = null; }
            subjects.Selected = null;
            showingChanged = false;
            changedButton.Checked = false;
            changedButton.Invalidate();
            ClearResults();
            ClearItems();
            List<SettingDef> hits = Hits(text);
            SettingsHeader h = new SettingsHeader("Search", hits.Count == 0
                ? "No setting matches “" + text + "”."
                : hits.Count + (hits.Count == 1 ? " setting matches “" : " settings match “") + text + "”. Enter opens the first.");
            h.Reset.Visible = false;
            results.Add(h);
            foreach (SettingDef d in hits)
            {
                SettingDef one = d;
                SettingPage p = SettingsCatalog.Page(d.Page);
                FlatButton show = SmallButton("Show", delegate { Open(one); });
                PolicyLock k;
                string lockText = locks.TryGetValue(d.Id, out k) ? SettingsPolicy.Text(k) + " " : "";
                SettingRow r = new SettingRow(PageGlyphs[Array.IndexOf(SettingsCatalog.Pages, p)], d.Title, lockText + p.Title + ": " + d.Summary, show);
                r.Marked = d.Changed(store);
                r.Locked = k != null;
                results.Add(r);
            }
            foreach (Control c in results) Add(c);
            Relayout();
        }

        void ClearResults()
        {
            if (results.Count == 0) return;
            ClearItems();
            foreach (Control c in results) c.Dispose();
            results.Clear();
        }

        void Open(SettingDef d)
        {
            quiet = true;
            search.Text = "";
            quiet = false;
            ShowPage(d.Page, d.Id);
        }

        // ---------- the pages ----------

        void BuildGeneral(List<Control> l)
        {
            ThemePicker segTheme = new ThemePicker(Palettes.Choices);
            segTheme.SelectedName = Theme.SavedName();
            segTheme.Changed += Safe.Wrap(delegate
            {
                Prefs.Set("Theme", segTheme.SelectedName);
                ApplyNewTheme(Theme.Named(segTheme.SelectedName));
            });
            Toggle watch = new Toggle();
            watch.On = Settings.WatchOnStart;
            watch.Changed += Safe.Wrap(delegate { Prefs.SetBool("WatchOnStart", watch.On); });
            l.Add(Bind("theme", new SettingRow(Glyphs2.Palette, "Theme", null, segTheme)));
            l.Add(Bind("watchonstart", new SettingRow(Glyphs.Watch, "Watch when TrackVice opens", null, watch)));
            Segmented segRefresh = new Segmented(RefreshModes.Names);
            segRefresh.Selected = (int)RefreshModes.Current;
            bool refreshPolicy = MainForm.RefreshByPolicy();
            segRefresh.Enabled = !refreshPolicy;
            segRefresh.Changed += Safe.Wrap(delegate
            {
                RefreshMode m = (RefreshMode)Math.Max(0, Math.Min(2, segRefresh.Selected));
                Prefs.Set(RefreshModes.PrefName, m.ToString());
                RefreshModes.Current = MainForm.ReadRefreshMode();
            });
            l.Add(Bind("refresh", new SettingRow(Glyphs2.Sync, "Refresh", null, segRefresh)));
        }

        void BuildDevice(List<Control> l)
        {
            Segmented segHistory = new Segmented(Settings.HistoryNames);
            segHistory.Selected = Settings.HistoryIndex;
            segHistory.Changed += Safe.Wrap(delegate
            {
                Settings.Hours = Settings.Histories[segHistory.Selected];
                ReadAgain = true;
            });
            Segmented segInterval = new Segmented(Settings.IntervalNames);
            segInterval.Selected = Settings.IntervalIndex;
            segInterval.Changed += Safe.Wrap(delegate
            {
                Prefs.Set("PollMs", Settings.Intervals[segInterval.Selected].ToString(System.Globalization.CultureInfo.InvariantCulture));
                if (IntervalChanged != null) IntervalChanged(this, EventArgs.Empty);
            });
            Segmented segStuck = new Segmented(Settings.StuckNames);
            segStuck.Selected = Settings.StuckIndex;
            segStuck.Changed += Safe.Wrap(delegate
            {
                Prefs.Set("StuckMinutes", Settings.StuckChoices[segStuck.Selected].ToString(System.Globalization.CultureInfo.InvariantCulture));
                if (StuckChanged != null) StuckChanged(this, EventArgs.Empty);
            });
            Toggle wmi = new Toggle();
            wmi.On = Settings.UseWmi;
            wmi.Changed += Safe.Wrap(delegate { Prefs.SetBool("UseWmi", wmi.On); ReadAgain = true; });
            Toggle events = new Toggle();
            events.On = Settings.UseEvents;
            events.Changed += Safe.Wrap(delegate { Prefs.SetBool("UseEvents", events.On); ReadAgain = true; });

            l.Add(new SectionTitle("Reading"));
            l.Add(Bind("history", new SettingRow(Glyphs2.Calendar, "History to read", null, segHistory)));
            l.Add(Bind("wmi", new SettingRow(Glyphs2.Apps, "ConfigMgr client WMI", null, wmi)));
            l.Add(Bind("events", new SettingRow(Glyphs.Log, "Event logs", null, events)));
            if (Program.IsAdmin)
            {
                SettingRow admin = new SettingRow(Glyphs.Shield, "Administrator rights", "TrackVice is running as administrator, so it can read every log, ESP key and WMI class.", null);
                admin.Value = "On";
                l.Add(Bind("admin", admin));
            }
            else
            {
                FlatButton bAdmin = SmallButton("Restart as administrator", delegate
                {
                    RestartRequested = true;
                    Close();
                });
                l.Add(Bind("admin", new SettingRow(Glyphs.Shield, "Administrator rights", null, bAdmin)));
            }
            l.Add(new SectionTitle("Watching"));
            l.Add(Bind("interval", new SettingRow(Glyphs2.Sync, "Read every", null, segInterval)));
            l.Add(Bind("stuck", new SettingRow(Glyphs2.Clock, "Warn when nothing changes for", null, segStuck)));
        }

        void BuildCustomers(List<Control> l)
        {
            FlatButton bOpen = SmallButton("Open", delegate
            {
                using (CustomersPage p = new CustomersPage(theme, CustomerUi.Book)) p.ShowDialog(this);
                // The customer in use may have changed, and with it the tenant, client ID and SMS Provider.
                if (client != null) client.Text = Prefs.Get("GraphClientId", "");
                if (tenant != null) tenant.Text = Prefs.Get("GraphTenant", "");
                if (server != null) server.Text = Prefs.Get("SccmServer", "");
                if (site != null) site.Text = Prefs.Get("SccmSite", "");
                UpdateCustomers();
            });
            FlatButton bCode = SmallButton("Customer code…", delegate
            {
                Customer c = CustomerUi.Book.Current;
                if (c != null) CustomerCodeDialog.Open(this, theme, c);
            });
            customersRow = Bind("customers", new SettingRow(Glyphs2.Device, "Customers", null, bOpen));
            codeRow = Bind("customercode", new SettingRow(Glyphs.Shield, "Customer code", null, bCode));
            l.Add(customersRow);
            l.Add(codeRow);
            l.AddRange(downloadUi.Build(Bind, delegate (string text, EventHandler click) { return SmallButton(text, click); }));
            BuildNaming(l);
            UpdateCustomers();
        }

        void UpdateCustomers()
        {
            if (customersRow == null) return;
            CustomerBook book = CustomerUi.Book;
            string cur = CustomerUi.CurrentName;
            customersRow.Desc = SettingsCatalog.Find("customers").Summary + " " + (book.Count == 0 ? "None saved yet." : book.Count + " saved. In use: " + (cur ?? "none") + ".");
            bool has = false;
            try { has = cur != null && CustomerCodeDialog.Has(cur); } catch (Exception) { }
            codeRow.Desc = SettingsCatalog.Find("customercode").Summary + " " + (has ? "" : cur == null ? "No customer is in use." : cur + " has no customer code. Customers > Set up a customer makes one.");
            codeRow.Accessory.Enabled = has;
            customersRow.Invalidate();
            codeRow.Invalidate();
            downloadUi.Refresh();
            Relayout();
        }

        void BuildIntune(List<Control> l)
        {
            client = Field(Prefs.Get("GraphClientId", ""), Dpi.S(300), true);
            client.TextChanged += Safe.Wrap(delegate
            {
                string v = client.Text.Trim();
                if (v.Length == 0) Prefs.Set("GraphClientId", null);
                else if (GraphClient.IsGuid(v)) Prefs.Set("GraphClientId", v);
            });
            tenant = Field(Prefs.Get("GraphTenant", ""), Dpi.S(300), false);
            tenant.TextChanged += Safe.Wrap(delegate
            {
                string v = tenant.Text.Trim();
                Prefs.Set("GraphTenant", v.Length == 0 ? null : v);
            });
            string kept = MainForm.KeptAccount;
            string who = CustomerUi.CurrentName ?? "Default";
            FlatButton bSignOut = SmallButton("Sign out", delegate { });
            signRow = Bind("signin", new SettingRow(Glyphs.Shield, "Intune sign-in", kept != null
                ? "Signed in as " + kept + " for " + who + ". The sign-in is kept encrypted for your Windows account. Sign out deletes it and the kept names."
                : "Not signed in for " + who + ". Sign in from Devices > Autopilot in Intune or Names from Intune. The sign-in is then kept until you sign out here.", bSignOut));
            bSignOut.Enabled = kept != null;
            bSignOut.Click += Safe.Wrap(delegate
            {
                MainForm.SignOutIntune();
                bSignOut.Enabled = false;
                signRow.Desc = "Signed out. The kept sign-in and names are deleted.";
                signRow.Invalidate();
                Relayout();
            });
            l.Add(new SectionTitle("Sign-in"));
            l.Add(signRow);
            Segmented segMethod = new Segmented("Browser", "A code");
            bool locked = SignInMethod.Locked;
            segMethod.Selected = SignInMethod.Current == SignInMethod.DeviceCode ? 1 : 0;
            segMethod.Enabled = !locked;
            segMethod.Changed += Safe.Wrap(delegate { SignInMethod.SetUser(segMethod.Selected == 1 ? SignInMethod.DeviceCode : SignInMethod.Browser); });
            SettingRow methodRow = Bind("signinmethod", new SettingRow(Glyphs2.Code, "Sign in with", null, segMethod));
            methodRow.Desc = methodRow.Desc + " " + SignInMethod.LocalhostHelp;
            l.Add(methodRow);
            SettingRow clientRow = Bind("clientid", new SettingRow(Glyphs2.Code, "Client ID", null, client));
            clientRow.Desc = clientRow.Desc.TrimEnd('.') + ", " + GraphClient.DefaultClientId + ".";
            l.Add(clientRow);
            l.Add(Bind("tenant", new SettingRow(Glyphs.Shield, "Tenant", null, tenant)));
            AddAppRegistration(l);
            l.Add(new SectionTitle("Names from Intune"));
            l.Add(NameRow("names.scripts", Glyphs2.Code));
            l.Add(NameRow("names.apps", Glyphs2.Apps));
            l.Add(NameRow("names.remediations", Glyphs.Shield));
            l.Add(NameRow("names.profiles", Glyphs2.Device));
            l.Add(new SectionTitle("Expected apps"));
            l.Add(ExpectedRow("expected.intune", Glyphs2.Apps, kept != null
                ? "Reads the apps assigned to the device from Intune with the sign-in of " + kept + "."
                : "Not signed in for " + who + ", so this source is not used until you sign in."));
            l.Add(ExpectedRow("expected.history", Glyphs2.Calendar, null));
        }

        // The apps a deployment is expected to bring, listed as waiting from the start. Each source has its own switch.
        SettingRow ExpectedRow(string id, string glyph, string desc)
        {
            SettingDef d = SettingsCatalog.Find(id);
            string key = d.Keys[0];
            Toggle tg = new Toggle();
            tg.On = Prefs.GetBool(key, d.Defaults[0] == "1");
            tg.Changed += Safe.Wrap(delegate { Prefs.SetBool(key, tg.On); });
            SettingRow row = Bind(id, new SettingRow(glyph, d.Title, null, tg));
            if (desc != null) row.Desc = desc + " " + row.Desc;
            return row;
        }

        // The lookups Devices > Names from Intune starts with ticked. Each needs a permission of its own.
        SettingRow NameRow(string id, string glyph)
        {
            SettingDef d = SettingsCatalog.Find(id);
            string key = d.Keys[0];
            Toggle tg = new Toggle();
            tg.On = Prefs.GetBool(key, d.Defaults[0] == "1");
            tg.Changed += Safe.Wrap(delegate { Prefs.SetBool(key, tg.On); });
            return Bind(id, new SettingRow(glyph, d.Title, null, tg));
        }

        void BuildSccm(List<Control> l)
        {
            server = Field(Prefs.Get("SccmServer", ""), Dpi.S(260), false);
            site = Field(Prefs.Get("SccmSite", ""), Dpi.S(80), false);
            site.MaxLength = 3;
            server.Leave += delegate { SaveSccm(); };
            site.Leave += delegate { SaveSccm(); };
            Toggle earlier = new Toggle();
            earlier.On = Prefs.GetBool("SccmEarlierRuns", false);
            earlier.Changed += Safe.Wrap(delegate { Prefs.SetBool("SccmEarlierRuns", earlier.On); });
            l.Add(new SectionTitle("SMS Provider"));
            l.Add(Bind("smsprovider", new SettingRow(Glyphs2.Device, "SMS Provider", null, server)));
            l.Add(Bind("sitecode", new SettingRow(Glyphs2.Code, "Site code", null, site)));
            l.Add(new SectionTitle("Task sequences"));
            l.Add(Bind("earlierruns", new SettingRow(Glyphs2.Calendar, "Show earlier runs", null, earlier)));
        }

        // Saved like SMS Provider connection does: on this PC and with the customer in use.
        void SaveSccm()
        {
            if (server == null || site == null) return;
            string srv = server.Text.Trim(), sc = site.Text.Trim();
            if (srv == Prefs.Get("SccmServer", "") && sc == Prefs.Get("SccmSite", "")) return;
            // The server was typed here, as on the SMS Provider page: it is confirmed once before anything connects to it on its own.
            if (srv.Length > 0 && srv != Prefs.Get("SccmServer", "")) SccmTrustUi.Confirm(this, srv);
            Prefs.Set("SccmServer", srv.Length == 0 ? null : srv);
            Prefs.Set("SccmSite", sc.Length == 0 ? null : sc);
            CustomerUi.Remember(delegate (Customer cu) { cu.SccmServer = srv; cu.SccmSite = sc; });
        }

        void BuildStorage(List<Control> l)
        {
            // A PC that never set up Hosted storage does not see it: only Publish agent update is here.
            if (HostedHere())
                foreach (Control c in YourStorageUi.SettingRows(theme, delegate { Relayout(); })) l.Add(c);
            FlatButton bPublish = SmallButton("Update the agents\u2026", delegate
            {
                bool setUp;
                using (PublishDialog p = PublishDialog.ForCustomer(theme)) { p.ShowDialog(this); setUp = p.WantsSetUp; }
                if (setUp)
                {
                    using (YourStorageDialog d = YourStorageDialog.ForLive(theme)) d.ShowDialog(this);
                    Relayout();
                }
            });
            l.Add(new SectionTitle("Agent updates"));
            l.Add(Bind("agentupdate", new SettingRow(Glyphs.Shield, "Update the agents", null, bPublish)));
        }

        void BuildUpdates(List<Control> l)
        {
            SettingDef check = SettingsCatalog.Find("updatecheck");
            foreach (Control c in UpdatesUi.SettingRows(theme, delegate { Relayout(); }))
            {
                SettingRow r = c as SettingRow;
                // The row of the policy says why it is off; the toggle gets the short text and More.
                if (r != null && r.Title == check.Title && r.Accessory is Toggle)
                {
                    r.Desc = check.Summary;
                    r.More = check.More;
                    Watch(r.Accessory);
                }
                l.Add(c);
            }
            foreach (Control c in UpdatesUi.LinkRows(theme)) l.Add(c);
        }

        void BuildLogVice(List<Control> l)
        {
            FlatButton bDownload = SmallButton("Download", delegate { DownloadLogVice(); });
            FlatButton bBrowse = SmallButton("Browse", delegate { BrowseLogVice(); });
            FlatButton bClear = SmallButton("Clear", delegate
            {
                Prefs.Set("LogVicePath", null);
                UpdateLogVice();
            });
            logViceRow = Bind("logvice", new SettingRow(Glyphs2.Folder, "LogVice", "", new ButtonStrip(bDownload, bBrowse, bClear)));
            l.Add(logViceRow);
            UpdateLogVice();
        }

        void UpdateLogVice()
        {
            string custom = Prefs.Get("LogVicePath", null);
            string found = LogViceLink.Find();
            string where;
            string version = LogViceGet.VersionOf(found);
            string has = version != null ? " Version " + version + "." : "";
            if (!string.IsNullOrEmpty(custom)) where = "Chosen: " + custom + (found == custom ? "." + has : " (not found)");
            else if (found != null) where = "Found: " + found + "." + has;
            else where = "Not found. Download gets it from GitHub, Browse chooses it.";
            logViceRow.Desc = SettingsCatalog.Find("logvice").Summary + " " + where + " LogVice 2.0 or later opens at the line behind a step and in TrackVice's theme.";
            logViceRow.Invalidate();
            RefreshMarks();
            Relayout();
        }

        // Opens the same question as a LogVice button, without opening logs afterwards.
        void DownloadLogVice()
        {
            LogViceContext c = null;
            foreach (Form f in Application.OpenForms)
            {
                MainForm m = f as MainForm;
                if (m != null) { c = m.LogViceContextNow(); break; }
            }
            if (c == null) { c = new LogViceContext(); c.Window = true; c.Admin = Program.IsAdmin; }
            bool find;
            using (LogViceDialog d = new LogViceDialog(theme, c, false))
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                find = d.FindChosen;
            }
            if (find) BrowseLogVice();
            else UpdateLogVice();
        }

        void BrowseLogVice()
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Filter = "LogVice|LogVice.exe|Programs|*.exe";
                d.Title = "Locate LogVice";
                if (d.ShowDialog(this) != DialogResult.OK) return;
                Prefs.Set("LogVicePath", d.FileName);
            }
            UpdateLogVice();
        }

        static string LocalFolder
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TrackVice"); }
        }

        // The switch for anonymous usage data, or why there is none.
        SettingRow UsageRow()
        {
            UsageData ud = Telemetry.Data;
            if (!ud.Available)
            {
                SettingRow no = new SettingRow(Glyphs.Shield, "Send anonymous usage data", "Not available in this build.", null);
                no.Value = "Not available";
                return Bind("usagedata", no);
            }
            if (ud.PolicyOff)
            {
                SettingRow pol = new SettingRow(Glyphs.Shield, "Send anonymous usage data", "Your organization has turned this off with the policy value " + UsageData.PolicyValue + ".", null);
                pol.Value = "Off";
                return Bind("usagedata", pol);
            }
            Toggle tog = new Toggle();
            tog.On = ud.IsOn;
            tog.Changed += Safe.Wrap(delegate { ud.SetOn(tog.On); });
            return Bind("usagedata", new SettingRow(Glyphs.Shield, "Send anonymous usage data", null, tog));
        }

        void BuildData(List<Control> l)
        {
            SettingRow store = Bind("settingsstore", new SettingRow(Glyphs2.Settings, "Where settings are stored", null, null));
            store.Desc += " " + Prefs.Location;
            FlatButton bFolder = SmallButton("Open folder", delegate
            {
                if (!Directory.Exists(LocalFolder)) { Safe.Say("Nothing is kept in " + LocalFolder + " yet."); return; }
                string show = LaunchGuard.ExplorerArgument(LocalFolder);
                try { if (show != null) Process.Start(LaunchGuard.ExplorerPath, show); } catch (Exception) { }
            });
            FlatButton bIntune = SmallButton("Intune / cloud", delegate { ShowPage(SettingsCatalog.Intune, "signin"); });
            SettingRow kept = null;
            FlatButton bDelete = SmallButton("Delete", delegate
            {
                if (MessageBox.Show(this, "Delete the names read from Intune and the logs downloaded from devices on this PC? They are read or downloaded again when needed. Sign-ins and customers are kept.", "Kept names and logs", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
                bool all = true;
                foreach (string f in new string[] { NameCache.DefaultFolder, DeviceLogs.Root })
                {
                    try { if (Directory.Exists(f)) Directory.Delete(f, true); }
                    catch (Exception) { all = false; }
                }
                // What is in memory goes too, so it is not written back to the folder.
                try { MainForm.agentNames.Clear(); MainForm.AgentSeen.Clear(); } catch (Exception) { }
                kept.Desc = all ? "Deleted. Names are read again from Intune the next time they are needed." : "Some files could not be deleted. A log may be open in another program.";
                kept.Invalidate();
                Relayout();
            });
            l.Add(new SectionTitle("On this PC"));
            l.Add(store);
            l.Add(Bind("settingsfile", new SettingRow(Glyphs2.Settings, "Settings file", null, new ButtonStrip(SmallButton("Export\u2026", delegate { ExportSettings(); }), SmallButton("Import\u2026", delegate { ImportSettings(); })))));
            l.Add(Bind("files", new SettingRow(Glyphs2.Folder, "Files on this PC", null, bFolder)));
            l.Add(new SectionTitle("What leaves this PC"));
            l.Add(Bind("sends", new SettingRow(Glyphs.Info, "What TrackVice sends", null, null)));
            l.Add(UsageRow());
            if (Telemetry.Data.Available)
            {
                FlatButton bSent = SmallButton("Show", delegate { using (UsageForm f = new UsageForm(theme, Telemetry.Data, Telemetry.ShotDemo ? UsageData.SampleId : null)) f.ShowDialog(this); });
                l.Add(Bind("usagesent", new SettingRow(Glyphs.Log, "What is sent", null, bSent)));
            }
            l.Add(new SectionTitle("Forget"));
            l.Add(Bind("signins", new SettingRow(Glyphs.Shield, "Sign-ins", null, bIntune)));
            kept = Bind("keptdata", new SettingRow(Glyphs2.Reset, "Kept names and logs", null, bDelete));
            l.Add(kept);
            l.Add(Bind("securitycheck", new SettingRow(Glyphs.Shield, "Security check of this PC", null, SmallButton("Open", delegate { using (PcSecurityDialog d = PcSecurityDialog.ForLive(theme, RecentStore.Current ?? new RecentStore(RecentStore.DefaultPath))) d.ShowDialog(this); }))));
            l.Add(Bind("removeall", new SettingRow(Glyphs2.Reset, "Remove TrackVice from this PC", null, SmallButton("Remove\u2026", delegate { RemoveAllDialog.Open(this, theme); }))));
        }

        void ExportSettings()
        {
            using (SaveFileDialog d = new SaveFileDialog())
            {
                d.Filter = SettingsTransfer.FileFilter;
                d.FileName = "TrackVice settings.json";
                d.Title = "Export settings";
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    LocalFiles.Export(d.FileName, SettingsTransfer.Export(store, Program.Version), new System.Text.UTF8Encoding(false));
                    Safe.Say("Settings saved to " + d.FileName + ".");
                }
                catch (Exception ex) { Safe.Say("The settings could not be saved: " + ex.Message); }
            }
        }

        void ImportSettings()
        {
            string text;
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Filter = SettingsTransfer.FileFilter;
                d.Title = "Import settings";
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    if (new FileInfo(d.FileName).Length > SettingsTransfer.MaxDocument) { Safe.Say("The file is too big for a settings file."); return; }
                    text = File.ReadAllText(d.FileName);
                }
                catch (Exception ex) { Safe.Say("The file could not be read: " + ex.Message); return; }
            }
            SettingsImport plan = SettingsTransfer.Plan(text, store);
            if (plan.Error != null || plan.Changes.Count == 0) { Safe.Say(SettingsTransfer.Describe(plan)); return; }
            string note = "";
            foreach (SettingDef d in SettingsTransfer.Touched(plan))
                if (locks.ContainsKey(d.Id)) note += "\r\n" + d.Title + " is set by your organization: the policy value stays in use.";
            if (MessageBox.Show(this, "Import these settings?\r\n\r\n" + SettingsTransfer.Describe(plan) + (note.Length > 0 ? "\r\n" + note : ""), "Import settings", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            SettingsTransfer.Apply(plan, store);
            Changed(SettingsTransfer.Touched(plan), delegate { ShowPage(SettingsCatalog.Data, "settingsfile"); });
        }

        TextBox Field(string value, int width, bool mono)
        {
            TextBox b = new TextBox();
            b.Width = width;
            b.Font = mono ? Fonts.Mono : Fonts.Ui;
            b.BorderStyle = BorderStyle.FixedSingle;
            b.BackColor = theme.Field;
            b.ForeColor = theme.Text;
            b.Text = value ?? "";
            return b;
        }

        // ---------- screenshots ----------

        // --page settings, settings-<subject>, commandline and shortcuts. With settings, --select is a search, the
        // ID of a setting to open highlighted, or narrow for the smallest window.
        public static bool IsShotPage(string page)
        {
            if (page == null) return false;
            return page == "settings" || page.StartsWith("settings-", StringComparison.Ordinal) || page == AboutDialog.CommandLinePart || page == AboutDialog.ShortcutsPart;
        }

        public static Form ForShot(Theme t, string page, string select)
        {
            if (page == AboutDialog.CommandLinePart || page == AboutDialog.ShortcutsPart) return new AboutDialog(t, page);
            if (select == "whatsnew-dialog") return new WhatsNewDialog(t);
            RememberPage = false;
            string sub = page.StartsWith("settings-", StringComparison.Ordinal) ? page.Substring(9) : null;
            if (sub == SettingsCatalog.Storage && select == "storage-gone") { YourStorageUi.UseDemoGone(); select = null; }
            else if (sub == SettingsCatalog.Storage && select == "nohosted") select = null;
            else if (sub == SettingsCatalog.Storage) YourStorageUi.UseDemo();
            SettingsDialog d = new SettingsDialog(t, sub ?? SettingsCatalog.General);
            SettingDef def = select != null ? SettingsCatalog.Find(select) : null;
            if (select == "narrow") d.Size = d.MinimumSize;
            else if (def != null) d.ShowPage(def.Page, def.Id);
            else if (!string.IsNullOrEmpty(select)) d.Shown += delegate { d.search.Text = select; };
            return d;
        }
    }

    public sealed partial class MainForm
    {
        // Help > Command line and Help > Keyboard shortcuts.
        void HelpPage(string part)
        {
            using (AboutDialog d = new AboutDialog(theme, part)) d.ShowDialog(this);
        }
    }
}
