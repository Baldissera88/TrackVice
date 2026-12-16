namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Windows.Forms;

    // Edit customer > Get it from Hosted storage: signs in to Azure when the account key is not kept, makes the
    // container and links of the customer and hands them to the editor. It is not modal, so the editor stays usable.
    sealed class CustomerLinkDialog : GuideForm
    {
        readonly OwnStorage own;
        readonly string customer;
        readonly Action<CustomerStorageResult> onDone;
        readonly FlatButton bMake, bNew;
        string result = "";
        bool finished;

        public CustomerLinkDialog(Theme t, IWeb web, ISecretStore secrets, bool isDemo, string customer, Action<CustomerStorageResult> onDone) : base("Get it from Hosted storage", t, web, isDemo)
        {
            // The links are signed again from the policies that are there, so the customer code kept here keeps working.
            this.customer = customer;
            this.onDone = onDone;
            own = OwnStorage.Load(secrets);
            Size = new Size(Dpi.S(780), Dpi.S(460));
            bMake = Button("Make", delegate { Make(); });
            bMake.Primary = true;
            bNew = Button("Make new links\u2026", delegate { MakeNew(); });
            Add(body);
            Rebuild();
            if (own != null && !own.KeyKept)
                Shown += delegate { if (SignIns.Has(this.web, Arm.ClientId, own.Tenant, Arm.Scope)) SignInOwn(); };
        }

        public static void Open(Control owner, Theme t, string customer, Action<CustomerStorageResult> done)
        {
            CustomerLinkDialog d = new CustomerLinkDialog(t, YourStorageUi.Web, YourStorageUi.Secrets, YourStorageUi.Demo, customer, done);
            d.FormClosed += delegate { d.Dispose(); };
            d.Show(owner.FindForm());
        }

        // The edit dialog of a made-up customer with no link, after the container and links were made in the demo storage.
        public static CustomerEditor ForShot(Theme t)
        {
            YourStorageUi.UseDemo();
            CustomerBook b = CustomerBook.Demo();
            Customer c = new Customer();
            c.Name = "Fabrikam";
            c.Tenant = "fabrikam.onmicrosoft.com";
            CustomerEditor e = new CustomerEditor(t, b, c);
            e.Got(CustomerStorageLink.Make(YourStorageUi.Web, YourStorageUi.Load(), c.Name, DateTime.UtcNow));
            e.Shown += delegate { e.ScrollToEnd(); };
            return e;
        }

        protected override void Build(List<Control> l)
        {
            l.Add(new SectionTitle(customer));
            if (own == null) { l.Add(Row(Glyphs.Info, "Hosted storage is not set up", "Set it up in Settings > Hosted storage and agents first.", null)); return; }
            if (!own.KeyKept) l.Add(OwnSignInRow(own, "The account key of " + own.Account + " is not kept on this PC. Sign in to read it for this step; it is not kept."));
            string container = BlobContainers.NameFor(customer);
            string what = "Makes the private container " + container + " in " + own.Account + ", or uses the one that is there. When it holds links of TrackVice already, they are signed again and nothing in Azure is changed, so devices and other PCs keep working. Otherwise the access policies " + CustomerAccess.Upload + " and " + CustomerAccess.Viewer + " are added and a viewer link and an upload link are signed, valid for 2 years. Other policies are kept.";
            l.Add(Row(Glyphs.Save, "Make the container and links", result.Length > 0 ? result : what, bMake));
            l.Add(Row(Glyphs2.Sync, "Make new links", "Only when the links in use must stop, for example after a leak. Replaces TrackVice's access policies on " + container + ". " + RotationWords.Warning, bNew));
            bMake.Enabled = !finished;
            bNew.Enabled = !finished;
        }

        void Make()
        {
            Run(false);
        }

        // The links in use stop: asked first, with what stops.
        void MakeNew()
        {
            if (busy || own == null || finished) return;
            if (!demo && MessageBox.Show(this, RotationWords.Ask(customer, own.Account) + " The links before stop within 30 seconds.", "New links", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
            Run(true);
        }

        void Run(bool newLinks)
        {
            if (busy || own == null || finished) return;
            if (CustomerStorageLink.NeedsSignIn(own, OwnSignedIn)) { note.Say("Sign in to Azure first.", true); return; }
            CustomerStorageResult r = null;
            Work(newLinks ? "Making new links..." : "Making the container and links...", delegate
            {
                r = CustomerStorageLink.Make(web, OwnWithKey(own), customer, DateTime.UtcNow, newLinks);
            }, delegate
            {
                finished = true;
                result = (r.ContainerWasThere ? "The container " + r.Container + " was there and is used." : "The container " + r.Container + " is made.")
                    + (r.LinksReused ? " Its links were signed again; nothing in Azure was changed." : newLinks ? " New links were made; the links before stop within 30 seconds. " + RotationWords.VaultOffer : "")
                    + " The viewer link is in the Upload location box. You can close this window.";
                onDone(r);
            }, null);
        }
    }
}
