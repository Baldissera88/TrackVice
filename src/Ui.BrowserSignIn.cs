namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Windows.Forms;

    // The two links in the footer of a window while its sign-in waits in the browser: sign in with a code instead, or
    // with another account. Made hidden; Show makes them appear for a sign-in in the browser.
    public sealed class SignInLinks
    {
        readonly List<Control> parts = new List<Control>();
        Action useCode, another;

        public SignInLinks(Panel footer, Func<string, EventHandler, FlatButton> make)
        {
            FlatButton bCode = make("Sign in with a code instead", delegate { Action a = useCode; if (a != null) a(); });
            FlatButton bOther = make("Use another account", delegate { Action a = another; if (a != null) a(); });
            foreach (FlatButton b in new FlatButton[] { bCode, bOther })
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
                parts.Add(b);
                parts.Add(gap);
            }
        }

        // Shows the links when d is a sign-in in the browser, else hides them.
        public void Show(DeviceCode d, Action code, Action otherAccount)
        {
            bool on = d != null && d.IsBrowser;
            useCode = on ? code : null;
            another = on ? otherAccount : null;
            foreach (Control c in parts) c.Visible = on;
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
