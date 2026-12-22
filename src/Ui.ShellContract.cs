namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Windows.Forms;

    // What a page of the new layout gives the shell. Frozen after phase 0: only additive changes, by the shell owner.
    public interface IShellPage : IThemed
    {
        string Id { get; }
        string Title { get; }
        // Dock=Fill panel; null for Watch, which uses the classic device view.
        Control View { get; }
        // Optional Dock=Top strip above the page; null if none.
        Control Head { get; }
        bool UsesTimeRange { get; }
        bool UsesCustomerFilter { get; }
        // The Overview read keeps running while this page is visible.
        bool UsesSnapshot { get; }
        // null when the page reads nothing remote.
        ReadStatus Connection { get; }

        void Activate(ShellContext ctx, string state);
        void Deactivate();
        void RangeChanged(TimeRange r);
        void CustomerChanged(string customer);
        void SnapshotChanged();
        void RefreshNow(bool force);
        string SaveState();
        bool HandleKey(Keys keyData);
        bool FocusSearch();
        void Shot(ShotRequest r);

        event EventHandler StateChanged;
    }

    // Defaults for a page: everything is a no-op. Dock=Fill.
    public abstract class ShellPage : Panel, IShellPage
    {
        protected ShellContext Ctx;
        protected Theme Theme;

        protected ShellPage()
        {
            Dock = DockStyle.Fill;
            DoubleBuffered = true;
        }

        public abstract string Id { get; }
        public abstract string Title { get; }
        public virtual Control View { get { return this; } }
        public virtual Control Head { get { return null; } }
        public virtual bool UsesTimeRange { get { return false; } }
        public virtual bool UsesCustomerFilter { get { return false; } }
        public virtual bool UsesSnapshot { get { return false; } }
        public virtual ReadStatus Connection { get { return null; } }

        public virtual void Activate(ShellContext ctx, string state) { Ctx = ctx; }
        public virtual void Deactivate() { }
        public virtual void RangeChanged(TimeRange r) { }
        public virtual void CustomerChanged(string customer) { }
        public virtual void SnapshotChanged() { }
        public virtual void RefreshNow(bool force) { }
        public virtual string SaveState() { return null; }
        public virtual bool HandleKey(Keys keyData) { return false; }
        public virtual bool FocusSearch() { return false; }
        public virtual void Shot(ShotRequest r) { }

        public event EventHandler StateChanged;

        protected void RaiseStateChanged()
        {
            EventHandler h = StateChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        public virtual void ApplyTheme(Theme t)
        {
            Theme = t;
            BackColor = t.Bg;
            ForeColor = t.Text;
            Invalidate();
        }
    }

    // A page that is not built yet. "<Title> comes in 3.0." in the middle.
    public sealed class PlaceholderPage : ShellPage
    {
        readonly string id, title;

        public PlaceholderPage(string id, string title)
        {
            this.id = id;
            this.title = title;
            AccessibleName = title;
        }

        public override string Id { get { return id; } }
        public override string Title { get { return title; } }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Theme == null || Fonts.Ui == null) return;
            using (SolidBrush b = new SolidBrush(Theme.Text2))
            using (StringFormat f = new StringFormat())
            {
                f.Alignment = StringAlignment.Center;
                f.LineAlignment = StringAlignment.Center;
                e.Graphics.DrawString(title + " comes in 3.0.", Fonts.Ui, b, ClientRectangle, f);
            }
        }
    }

    public sealed class ShotRequest
    {
        // The skipped steps of a task sequence are rows (--skipped show).
        public bool ShowSkipped;
        public string Select;
        public int Tab = -1;
        public bool Offline;
        // Watch: "compact" or "comfortable"; "open", "folded" or "auto"; the top and the details folded.
        public string Rows, Groups;
        public bool TopFolded, DetailsFolded;
    }

    // What the shell gives every page.
    public sealed class ShellContext
    {
        public ViewState View;
        public Func<Theme> Theme;
        // May return null before the first read.
        public Func<OverviewSnapshot> Snapshot;
        public Func<List<IOverviewSource>> Sources;
        // Page id, state: ShowShellPage(id, state, true).
        public Action<string, string> Go;
        public Action<string> Status;
        // A read problem of one place (key) in the status line, or null when its last read worked: the line it put
        // there goes back to the summary.
        public Action<string, string> Problem;
        // RefreshOverview(force).
        public Action<bool> ReadSnapshot;
        // A cached RangeReport; the callback runs on the UI thread.
        public Action<OverviewFilter, Action<RangeReport>> Report;
        // An overview demo or a shot: no network.
        public Func<bool> IsDemo;
        // The device lists beyond the snapshot window, one cache for the Devices and Customers pages.
        public RangeListCache RangeLists;
    }
}
