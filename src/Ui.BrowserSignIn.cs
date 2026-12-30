namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Windows.Forms;

    // Copies the message for the administrator of the tenant, with the permissions of the sign-in it stands beside. The
    // text is AdminConsent.Message; every Copy message to admin button of a window goes through here.
    public static class AdminCopy
    {
        public static bool Copy(string tenant, string clientId, string scopes)
        {
            return CopyText(AdminConsent.Message(tenant, string.IsNullOrEmpty(clientId) ? GraphClient.DefaultClientId : clientId, scopes));
        }

        // Copies a message made by AdminConsent.Message. When its link is for an app that is not one of Microsoft's two,
        // the window says so first: only the person at this PC can know whose app registration that client ID is.
        public static bool CopyText(string message)
        {
            string warn = AdminConsent.OwnAppWarning(AdminConsent.ClientOf(message));
            if (warn != null) MessageBox.Show(Form.ActiveForm, warn, AdminConsent.CopyLabel, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return Menus.Copy(message);
        }
    }

    // The two links in the footer of a window while its sign-in waits in the browser: sign in with a code instead, or
    // with another account. Made hidden; Show makes them appear for a sign-in in the browser.
    public sealed class SignInLinks
    {
        readonly List<Control> parts = new List<Control>();
        // The button and the gap before it that copy the message for an administrator. Only shown when Show is given the action.
        readonly List<Control> adminParts = new List<Control>();
        Action useCode, another, admin;

        public SignInLinks(Panel footer, Func<string, EventHandler, FlatButton> make)
        {
            FlatButton bCode = make("Sign in with a code instead", delegate { Action a = useCode; if (a != null) a(); });
            FlatButton bOther = make("Use another account", delegate { Action a = another; if (a != null) a(); });
            FlatButton bAdmin = make(AdminConsent.CopyLabel, delegate { Action a = admin; if (a != null) a(); });
            foreach (FlatButton b in new FlatButton[] { bCode, bOther, bAdmin })
            {
                b.Dock = DockStyle.Right;
                b.Visible = false;
                footer.Controls.Add(b);
                Panel gap = new Panel();
                gap.Dock = DockStyle.Right;
                gap.Width = Dpi.S(8);
                gap.Visible = false;
                footer.Controls.Add(gap);
                gap.BringToFront();
                b.BringToFront();
                List<Control> into = ReferenceEquals(b, bAdmin) ? adminParts : parts;
                into.Add(b);
                into.Add(gap);
            }
        }

        // Shows the links when d is a sign-in in the browser, else hides them.
        // copyAdmin, when given, adds the button that copies the message for an administrator of the tenant, for a
        // sign-in with a code too.
        public void Show(DeviceCode d, Action code, Action otherAccount, Action copyAdmin = null)
        {
            bool on = d != null && d.IsBrowser;
            useCode = on ? code : null;
            another = on ? otherAccount : null;
            admin = d != null ? copyAdmin : null;
            foreach (Control c in parts) c.Visible = on;
            foreach (Control c in adminParts) c.Visible = admin != null;
        }

        // After a sign-in that did not work: the message can still be copied.
        public void ShowAdmin(Action copyAdmin)
        {
            Show(null, null, null);
            admin = copyAdmin;
            foreach (Control c in adminParts) c.Visible = copyAdmin != null;
        }

        public void Hide()
        {
            Show(null, null, null);
        }
    }

    // Brings a window back to the front when the sign-in in the browser has ended, as the browser was in front until then.
    public static class WindowFront
    {
        public static void Bring(Form f)
        {
            if (f == null || f.IsDisposed) return;
            try
            {
                if (f.WindowState == FormWindowState.Minimized) f.WindowState = FormWindowState.Normal;
                // Windows does not let a program take the front by itself; this brings the window up without taking the keys.
                bool top = f.TopMost;
                f.TopMost = true;
                f.TopMost = top;
                f.Activate();
            }
            catch (Exception) { }
        }
    }
}
