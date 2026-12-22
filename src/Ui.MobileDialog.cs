namespace TrackVice
{
    using System;
    using System.Drawing;
    using System.Windows.Forms;

    // The Mobile page in the classic layout: a window that hosts the same MobilePanel as the new layout's page, so the two look
    // and work alike. Devices > Phones and tablets in Intune...
    public sealed class MobileDialog : Form
    {
        readonly MobilePanel panel;
        Theme theme;

        public MobileDialog(Theme t, MobileHost host)
        {
            theme = t;
            Text = "Phones and tablets in Intune";
            Icon = Program.AppIcon();
            Font = Fonts.Ui;
            KeyPreview = true;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            Size = new Size(Dpi.S(1180), Dpi.S(780));
            MinimumSize = new Size(Dpi.S(760), Dpi.S(520));
            DialogFit.Keep(this);
            BackColor = t.Bg;
            ForeColor = t.Text;
            panel = new MobilePanel(host, true);
            panel.Dock = DockStyle.Fill;
            Controls.Add(panel);
            panel.ApplyTheme(t);
            Draw.Follow(this, delegate { return theme; });
            Shown += Safe.Wrap(delegate { panel.Start(); });
            FormClosed += delegate { panel.Stop(); panel.Forget(); };
        }

        public MobilePanel Panel { get { return panel; } }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { Close(); return true; }
            if (keyData == Keys.F5) { panel.Refresh(true); return true; }
            if (keyData == (Keys.Control | Keys.F)) { if (panel.FocusSearch()) return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        // --demo mobile --remote mobile: the dialog with made-up phones, for the picture.
        public static MobileDialog ForShot(Theme t, MobileHost host, string pick)
        {
            MobileDialog d = new MobileDialog(t, host);
            d.Shown += Safe.Wrap(delegate { d.panel.Shot(pick, null, null, false, false); });
            return d;
        }
    }

    public sealed partial class MainForm
    {
        // The window's side of the Mobile page: the sign-in of the customer in use and the calls the page makes. --demo mobile
        // gives made-up phones and no network.
        MobileHost MakeMobileHost()
        {
            MobileHost h = new MobileHost();
            bool demo = start.IsMobileDemo;
            h.Demo = demo;
            h.Customer = delegate { return demo ? "Contoso" : MobileCustomer(); };
            // The sign-in is the one of the customer in use: a page filtered to another customer asks to sign in (which switches).
            h.SignedIn = delegate { return demo || (graph != null && graph.SignedIn && MobileCustomerInUse()); };
            h.ConsentMissing = delegate { return graph != null && graph.SignedIn && !graph.CanReadMobile; };
            h.ExpiredText = delegate { return graph != null ? graph.ExpiredText : null; };
            h.Source = delegate
            {
                if (demo) return MobileSeam.DemoSource();
                GraphClient g = graph;
                if (g == null || !g.SignedIn || MobileSeam.GraphSource == null) return null;
                return MobileSeam.GraphSource(g);
            };
            h.NoSourceText = delegate { return "This version of TrackVice has no reader for phones and tablets yet."; };
            h.SignIn = delegate { MobileSignIn(); };
            h.AdminMessage = delegate
            {
                GraphClient g = graph;
                return MobileConsent.AdminText(g != null ? g.Tenant : Prefs.Get("GraphTenant", ""), g != null ? g.ClientId : Prefs.Get("GraphClientId", ""), g != null ? g.Scopes : GraphClient.Scope);
            };
            h.RoleRequest = delegate { return MobileConsent.RoleRequest(graph != null ? graph.Account : "", demo ? "Contoso" : CustomerUi.CurrentName); };
            h.OpenIntune = delegate (string id)
            {
                if (demo) { Status("Demo: Intune is not opened."); return; }
                // One phone opens its device page. With no phone the plain portal opens: the address of the devices-by-platform
                // page (.../Microsoft_Intune_Devices/DevicesMenu/~/mobileDevices) is not verified, so it is not used.
                string link = PortalLinks.Intune(id) ?? "https://intune.microsoft.com/";
                OpenLink(link);
            };
            h.Copy = delegate (string text) { if (Menus.Copy(text)) Status("Copied to the clipboard."); };
            h.Status = delegate (string text) { Status(text); };
            h.ThrottledUntilUtc = delegate
            {
                GraphClient g = graph;
                return g != null && g.Gate.BlockedUntilUtc.HasValue ? g.Gate.BlockedUntilUtc.Value : DateTime.MinValue;
            };
            return h;
        }

        // The customer the page shows: the one the customer filter names, else the customer in use.
        string MobileCustomer()
        {
            string f = view != null ? view.Customer : null;
            return !string.IsNullOrEmpty(f) ? f : (CustomerUi.CurrentName ?? "");
        }

        bool MobileCustomerInUse()
        {
            return string.Equals(MobileCustomer(), CustomerUi.CurrentName ?? "", StringComparison.OrdinalIgnoreCase);
        }

        // Signs in to Intune with the permissions of the Mobile page added: the same sign-in dialog as for the pre-flight check.
        // The page reads again when the window is back.
        void MobileSignIn()
        {
            if (start.IsMobileDemo) return;
            // A page filtered to another customer: that customer becomes the one in use first, with its own sign-in if it has one.
            if (!MobileCustomerInUse())
            {
                Customer c = CustomerUi.Book.Find(MobileCustomer());
                if (c != null) CustomerUi.Switch(c);
            }
            if (graph == null || !graph.SignedIn || !graph.CanReadMobile || graph.ExpiredText != null) MobileSignInDialog();
            if (lastMobileDialog != null) { lastMobileDialog.Panel.Refresh(true); return; }
            IShellPage p = activePage;
            if (p != null && p.Id == ShellPages.Mobile) p.RefreshNow(true);
        }

        void MobileSignInDialog()
        {
            using (RemoteDialog r = new RemoteDialog(RemoteDialog.Intune, theme, null, null, false))
            {
                r.Text = "Sign in for phones and tablets";
                r.NamesOnly = true;
                // All of them: the window makes a new sign-in, which has only the usual permissions by itself.
                r.MoreScopes = MobileConsent.Missing(GraphClient.Scope);
                r.ShowDialog(this);
                if (r.Graph == null || !r.Graph.SignedIn) return;
                intuneCatalog = r.Catalog;
                graph = r.Graph;
                KeepSignIn(graph);
            }
        }

        // Sign-out and customer switch: the phones that were read go from memory.
        void ForgetMobile()
        {
            IShellPage p;
            if (shellPages.TryGetValue(ShellPages.Mobile, out p))
            {
                V3MobilePage mp = p as V3MobilePage;
                if (mp != null) mp.Panel.Forget();
            }
            if (lastMobileDialog != null) lastMobileDialog.Panel.Forget();
        }

        IShellPage MakeMobilePage()
        {
            return new V3MobilePage(MakeMobileHost());
        }

        // Devices > Phones and tablets in Intune...: the classic layout's window, with the same control as the page.
        void OpenMobileDialog()
        {
            using (MobileDialog d = new MobileDialog(theme, MakeMobileHost()))
            {
                lastMobileDialog = d;
                d.ShowDialog(this);
                lastMobileDialog = null;
            }
        }

        MobileDialog lastMobileDialog;
    }
}
