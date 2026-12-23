namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Drawing.Drawing2D;
    using System.Security.Cryptography;
    using System.Windows.Forms;

    // What the live view windows need of a customer: where its storage is, the settings, the links made on this PC.
    sealed class LiveViewContext
    {
        public Customer Customer;
        public CustomerBook Book;
        public ISecretStore Secrets;
        public IUpdateKeyStore Keys;
        public IWeb Web;
        public bool Demo;
        public string Code;
        public LiveViewPlace Place;
        public LiveViewLinks Links;
        // The demo signs with the made-up key at once; a real window signs in to the customer's Azure first.
        public LiveViewAccount DemoAccount;
        // The published TrackVice version where the customer's agents read updates, when known.
        public string Published;
        public byte[] Page;

        public LiveViewConfig Config
        {
            get { return Customer.Live; }
        }

        public string Name
        {
            get { return Customer.Name; }
        }

        public static LiveViewContext For(Customer c)
        {
            LiveViewContext x = new LiveViewContext();
            x.Customer = c;
            x.Book = CustomerUi.Book;
            x.Secrets = YourStorageUi.Secrets;
            x.Keys = YourStorageUi.Keys;
            x.Web = YourStorageUi.Web;
            x.Code = CustomerCodes.Load(x.Secrets, c.Name);
            OwnStorage own = null;
            try { own = YourStorageUi.Load(); } catch (Exception) { }
            x.Place = LiveViewPlace.Of(x.Code, own);
            x.Links = LiveViewLinks.Load(x.Secrets, c.Name);
            x.Page = LiveViewPage.Embedded();
            return x;
        }

        // Contoso with customer storage in the demo account. on: live view is turned on, with links made before.
        public static LiveViewContext ForDemo(bool on)
        {
            LiveViewContext x = new LiveViewContext();
            x.Demo = true;
            DemoLiveWeb web = new DemoLiveWeb();
            x.Web = web;
            x.Secrets = new MemorySecrets();
            x.Keys = YourStorageUi.DemoKeys();
            CustomerBook book = CustomerBook.Demo();
            Customer c = book.Find(LiveViewDemo.Customer).Copy();
            using (RSACryptoServiceProvider key = UpdateKeys.Load(x.Keys))
            {
                x.Code = LiveViewDemo.Code(key);
                c.Live = LiveViewDemo.Config(false);
                x.Links = on ? LiveViewDemo.TurnedOn(web, c.Live, key, x.Code, DateTime.UtcNow) : new LiveViewLinks();
            }
            book.Update(c.Name, c);
            x.Book = book;
            x.Customer = book.Find(c.Name);
            x.Place = LiveViewPlace.Of(x.Code, null);
            x.Page = LiveViewPage.Embedded();
            x.Published = "2.7.2";
            LiveViewAccount a = new LiveViewAccount();
            a.Name = DemoLiveWeb.Account;
            a.BlobEndpoint = DemoLiveWeb.Endpoint;
            a.Key = DemoLiveWeb.Key;
            a.Id = DemoLiveWeb.AccountId;
            x.DemoAccount = a;
            return x;
        }

        public void SaveLinks()
        {
            try { Links.Save(Secrets, Customer.Name); } catch (Exception) { }
        }

        // Keeps a change of the settings in the customer book.
        public void SaveConfig()
        {
            Customer have = Book.Find(Customer.Name);
            if (have == null) return;
            Customer c = have.Copy();
            c.Live = Customer.Live == null ? null : Customer.Live.Copy();
            Book.Update(have.Name, c);
            if (!Demo && Book == CustomerUi.Book) Book.Save();
            Customer = Book.Find(c.Name);
        }

        // The finished deployments of this customer that TrackVice on this PC knows, for the agents' time left.
        public string HistoryText()
        {
            if (Demo) return "";
            try
            {
                DeploymentHistory h = DeploymentHistory.Shared ?? DeploymentHistory.Load(DeploymentHistory.DefaultPath);
                return LiveViewHistory.Make(h, Name);
            }
            catch (Exception) { return ""; }
        }

        public RSACryptoServiceProvider Key()
        {
            return UpdateKeys.Load(Keys);
        }

        public string Upload
        {
            get { try { return Secrets.Load(LiveViewService.UploadSecret(Name)); } catch (Exception) { return null; } }
            set { Secrets.Save(LiveViewService.UploadSecret(Name), value); }
        }

        // TrackVice's own write link for names.json; Turn off forgets it.
        public string NamesLink
        {
            get { try { return Secrets.Load(LiveViewService.NamesSecret(Name)); } catch (Exception) { return null; } }
            set { Secrets.Save(LiveViewService.NamesSecret(Name), value); }
        }

        public string PageUrl
        {
            get { try { return Secrets.Load(LiveViewService.PageSecret(Name)); } catch (Exception) { return null; } }
            set { Secrets.Save(LiveViewService.PageSecret(Name), value); }
        }

        // The policy names on the container now, when they were read in this window; else null, and only time counts.
        public ICollection<string> KnownPolicies;
    }

    static class LiveViewUi
    {
        // Before Publish agent update: the page for each customer with live view on, with a sign-in that needs no question.
        public static List<string> PagesFirst(IList<UpdateLocation> places)
        {
            IWeb web = YourStorageUi.Web;
            List<Customer> all = new List<Customer>();
            try { all.AddRange(CustomerUi.Book.All); } catch (Exception) { }
            return LiveViewPublish.PagesFirst(places, all, delegate (Customer c)
            {
                if (!SignIns.Has(web, Arm.ClientId, c.Tenant, Arm.Scope)) return null;
                WebSignIn s = SignIns.Get(web, Arm.ClientId, c.Tenant, Arm.Scope);
                if (!s.SignedIn && !s.Quiet()) return null;
                LiveViewPlace place = LiveViewPlace.Of(CustomerCodes.Load(YourStorageUi.Secrets, c.Name), YourStorageUi.Load());
                if (!place.Usable) return null;
                LiveViewAccount a = LiveViewService.Open(new Arm(web, s.Token), place.Account);
                ForNames(a, c.Name);
                return a;
            }, web, LiveViewPage.Embedded(), DateTime.UtcNow);
        }

        // The names for names.json, and where the write link it gets is kept, for the background refresh.
        public static void ForNames(LiveViewAccount a, string customer)
        {
            if (a == null) return;
            a.Names = NamesFor(customer);
            string name = customer;
            a.KeepNamesLink = delegate (string link) { YourStorageUi.Secrets.Save(LiveViewService.NamesSecret(name), link); };
        }

        // The names read from Intune for the customer's agent sessions, for names.json: only items seen in the agent
        // uploads of the last 7 days. Null when there are none.
        public static Dictionary<string, string> NamesFor(string customer)
        {
            try
            {
                DateTime now = DateTime.UtcNow;
                Dictionary<string, string> n = LiveViewNames.OnlySeen(new AgentNameCache(NameCache.DefaultFolder).Get(customer), MainForm.AgentSeen.Get(customer, now), now);
                return n.Count > 0 ? n : null;
            }
            catch (Exception) { return null; }
        }
    }

    // A text box in the look of the app: the field colour and a thin rounded border of the theme, not the black border
    // of a plain TextBox.
    sealed class ThemedField : Panel, IThemed
    {
        Theme theme = Theme.Light();
        public readonly TextBox Box;

        public ThemedField(TextBox box, int width)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Box = box;
            box.BorderStyle = BorderStyle.None;
            Width = Dpi.S(width);
            Height = Math.Max(Dpi.S(30), box.PreferredHeight + Dpi.S(12));
            box.Location = new Point(Dpi.S(9), (Height - box.PreferredHeight) / 2 + 1);
            box.Width = Width - Dpi.S(18);
            box.GotFocus += delegate { Invalidate(); };
            box.LostFocus += delegate { Invalidate(); };
            Controls.Add(box);
            Cursor = Cursors.IBeam;
            MouseDown += delegate { box.Focus(); };
        }

        public void ApplyTheme(Theme t)
        {
            theme = t;
            BackColor = t.Card;
            Box.BackColor = t.Field;
            Box.ForeColor = t.Text;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : theme.Card);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Shapes.Fill(g, r, Dpi.S(6), theme.Field);
            Shapes.Stroke(g, r, Dpi.S(6), Box.Focused ? theme.Accent : theme.FieldStroke, Box.Focused ? 1.5f : 1f);
        }
    }

    // The link that was just made: a card with the masked link, when it ends, and the two ways to copy it.
    sealed class LiveLinkCard : Panel, IThemed, IMeasured
    {
        Theme theme = Theme.Light();
        readonly string title, link, meta;
        readonly ButtonStrip buttons;

        public LiveLinkCard(string title, string link, string meta, params Control[] actions)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            this.title = title;
            this.link = link;
            this.meta = meta;
            AccessibleName = title;
            AccessibleDescription = meta;
            buttons = new ButtonStrip(actions);
            Controls.Add(buttons);
        }

        int LinkH
        {
            get { return Fonts.Mono.Height + Dpi.S(16); }
        }

        public int Measure(int width)
        {
            return Dpi.S(16) + Fonts.UiSemibold.Height + Dpi.S(10) + LinkH + Dpi.S(8) + Draw.WrapHeight(meta, Fonts.Small, width - Dpi.S(56)) + Dpi.S(12) + buttons.Height + Dpi.S(16);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            buttons.Location = new Point(Dpi.S(36), Height - Dpi.S(16) - buttons.Height);
        }

        Color Fill
        {
            get { return Theme.Mix(theme.Card, theme.OkFg, theme.IsDark ? 0.10f : 0.06f); }
        }

        public void ApplyTheme(Theme t)
        {
            theme = t;
            BackColor = t.Bg;
            buttons.ApplyTheme(t);
            buttons.BackColor = Fill;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(theme.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Shapes.Fill(g, r, Dpi.S(8), Fill);
            Shapes.Stroke(g, r, Dpi.S(8), Theme.Mix(theme.Divider, theme.OkFg, 0.55f), 1f);
            int x = Dpi.S(36), w = Width - x - Dpi.S(20);
            int y = Dpi.S(16);
            int d = Dpi.S(12);
            using (SolidBrush b = new SolidBrush(theme.OkFg)) g.FillEllipse(b, Dpi.S(14), y + Fonts.UiSemibold.Height / 2 - d / 2, d, d);
            using (Pen p = new Pen(Theme.Mix(theme.OkFg, Color.White, 0.9f), Dpi.S(2)))
            {
                float cx = Dpi.S(14), cy = y + Fonts.UiSemibold.Height / 2f - d / 2f;
                g.DrawLines(p, new PointF[] { new PointF(cx + d * 0.25f, cy + d * 0.52f), new PointF(cx + d * 0.43f, cy + d * 0.70f), new PointF(cx + d * 0.76f, cy + d * 0.32f) });
            }
            Draw.Text(g, title, Fonts.UiSemibold, new Rectangle(x, y, w, Fonts.UiSemibold.Height + 2), theme.Text, Draw.Line);
            y += Fonts.UiSemibold.Height + Dpi.S(10);
            RectangleF box = new RectangleF(x, y, w, LinkH);
            Shapes.Fill(g, box, Dpi.S(5), theme.Field);
            Shapes.Stroke(g, box, Dpi.S(5), theme.FieldStroke, 1f);
            Draw.Text(g, link, Fonts.Mono, new Rectangle(x + Dpi.S(10), y, w - Dpi.S(20), LinkH), theme.Text2, Draw.Line | TextFormatFlags.PathEllipsis);
            y += LinkH + Dpi.S(8);
            Draw.Text(g, meta, Fonts.Small, new Rectangle(x, y, w, Draw.WrapHeight(meta, Fonts.Small, w) + 2), theme.Text2, Draw.Wrap);
        }
    }

    // Share live view... on a device: a link to a web page that follows this device, for a user, a colleague or a
    // service desk without TrackVice. The link is signed with the account key of the customer's storage, read for the moment.
    sealed class LiveShareDialog : GuideForm
    {
        public const string Shot = "liveshare";
        readonly LiveViewContext x;
        readonly LiveShareTarget target;
        readonly Segmented sExpiry, sView;
        readonly TextBox tNote;
        readonly ThemedField fNote;
        readonly FlatButton bMake, bArm;
        WebSignIn armIn;
        string armText = "";
        LiveLink made;
        string firewall;
        // What the main window opens after this one closed: the customer's live view window, or Publish agent update.
        public string After;
        public const string OpenCustomer = "liveview", OpenPublish = "publish";

        public LiveShareDialog(Theme t, LiveViewContext ctx, LiveShareTarget target) : base("Share live view", t, ctx.Web, ctx.Demo)
        {
            x = ctx;
            this.target = target;
            Size = new Size(Dpi.S(820), Dpi.S(700));
            sExpiry = Kept(new Segmented("8 h", "24 h", "3 days", "7 days"));
            sExpiry.Selected = 1;
            sExpiry.AccessibleName = "Link ends after";
            sExpiry.Changed += delegate { if (made == null) Rebuild(); };
            sView = Kept(new Segmented("Simple", "Technical"));
            sView.AccessibleName = "Opens in";
            tNote = Field(300, false);
            tNote.MaxLength = LiveViewContract.CapNote;
            tNote.AccessibleName = "Note";
            fNote = Kept(new ThemedField(tNote, 300));
            bMake = Button("Make link", delegate { Make(); });
            bMake.Primary = true;
            bMake.Glyph = Glyphs2.Sync;
            bMake.AutoWidth();
            bArm = Button("Sign in", delegate { SignInAzure(false); });
            Add(body);
            Rebuild();
        }

        public static LiveShareDialog ForShot(Theme t, string select)
        {
            LiveViewContext ctx = LiveViewContext.ForDemo(select != "off");
            LiveShareTarget tg = new LiveShareTarget();
            tg.Device = "CONTOSO-LT0417";
            tg.Sid = "5d0c2b7e9f1a4c3d8e6b0a2f4c6e8d1b";
            tg.LiveId = select == "old" ? null : "3b34c9fa3546c0fb44a45f68139a516a";
            tg.AgentVersion = select == "old" ? "2.7.2" : "2.8.0";
            LiveShareDialog d = new LiveShareDialog(t, ctx, tg);
            if (select == "made" || select == "old") d.Shown += delegate { d.tNote.Text = "Sent to Anna in Teams"; d.Make(); };
            return d;
        }

        int Hours
        {
            get { return LiveViewContract.DeviceHours[Math.Max(0, Math.Min(3, sExpiry.Selected))]; }
        }

        bool Signed
        {
            get { return demo || (armIn != null && armIn.SignedIn); }
        }

        protected override void Build(List<Control> l)
        {
            l.Add(new SectionTitle("Share live view · " + (target.Device ?? "this device")));
            if (x.Place.Later)
            {
                StatusCard later = new StatusCard(StatusCard.Kinds.Note, Features.ComingLater, Features.LiveHostedLater);
                l.Add(later);
                return;
            }
            if (!x.Place.Usable)
            {
                l.Add(new StatusCard(StatusCard.Kinds.Note, "Live view is not available for " + x.Name, x.Place.Problem(x.Name)));
                return;
            }
            if (!x.Customer.LiveOn)
            {
                FlatButton on = SmallButton("Turn on live view…", delegate { After = OpenCustomer; Close(); });
                on.Primary = true;
                on.AutoWidth();
                l.Add(new StatusCard(StatusCard.Kinds.Note, "Live view is not turned on for " + x.Name + ".", "Turn it on once per customer: TrackVice makes two private containers in " + (x.Place.Account ?? "the customer's storage") + ", publishes the page and tells the agents. Then you can share a device in seconds.", on));
                return;
            }
            if (made != null) LinkCard(l);
            if (!target.AgentReady)
            {
                string ver = string.IsNullOrEmpty(target.AgentVersion) ? "" : " (" + target.AgentVersion + ")";
                string desc = "This device's agent" + ver + " is too old for live view. It updates itself, usually within 10 minutes after 2.8 is there for this customer's devices; this link then starts working. Or follow it in TrackVice. Links made while the agent was older follow this deployment only.";
                bool behind = x.Published == null || !SemVer.IsValid(x.Published) || SemVer.Compare(x.Published, LiveViewContract.MinAgent) < 0;
                if (behind)
                {
                    FlatButton pub = SmallButton("Update the agents…", delegate { After = OpenPublish; Close(); });
                    pub.AutoWidth();
                    l.Add(new StatusCard(StatusCard.Kinds.Waiting, "Agent too old for live view", desc, pub));
                }
                else l.Add(new StatusCard(StatusCard.Kinds.Waiting, "Agent too old for live view", desc));
            }
            if (made != null)
            {
                Others(l);
                return;
            }
            FlatButton change = SmallButton("Change…", delegate { After = OpenCustomer; Close(); });
            change.Outline = true;
            l.Add(Row(Glyphs.Shield, "What they see", x.Config.WhatText() + " The person who opens the link cannot change this.", change));
            l.Add(Row(Glyphs2.Clock, "Link ends after", "The link stops on its own then. You can stop it earlier under Customers > Live view.", sExpiry));
            l.Add(Row(Glyphs2.Device, "Opens in", "Simple shows plain words for the person at the PC. Technical shows every item and code.", sView));
            l.Add(Row(Glyphs.Save, "Note", "For you, so you know later who has the link. It stays on this PC.", fNote));
            if (!demo)
            {
                bool signed = Signed;
                bArm.Text = signed ? "Signed in" : pending != null && armIn != null ? PendingLabel : "Sign in";
                bArm.Enabled = !signed;
                bArm.AutoWidth();
                l.Add(Row(Glyphs2.Sync, "Sign in to the customer's Azure", armText.Length > 0 ? armText : "The link is signed with the account key of " + x.Place.Account + ", read for this moment and not kept. Needs Storage Account Contributor on it. Make link signs in when needed.", bArm));
            }
            if (firewall != null) l.Add(new StatusCard(StatusCard.Kinds.Waiting, "Storage firewall", firewall + " Viewers on other networks see an error."));
            DateTime ends = DateTime.UtcNow.AddHours(Hours);
            l.Add(Row(Glyphs.Info, "Before you send it", LiveViewService.Notice(x.Name, ends, true), null));
            l.Add(Row(Glyphs2.Sync, "Make the link", "TrackVice makes a link that can only read this device. You copy it in the next step.", bMake));
            Others(l);
        }

        void LinkCard(List<Control> l)
        {
            LiveLink k = made;
            FlatButton copy = SmallButton("Copy link", delegate { note.Say(Menus.Copy(k.Link) ? "Copied the link. Paste it in a chat or a mail." : "The link could not be copied.", false); });
            copy.Primary = true;
            copy.Glyph = Glyphs.Copy;
            copy.AutoWidth();
            copy.Width += Dpi.S(8);
            FlatButton msg = SmallButton("Copy as message", delegate { note.Say(Menus.Copy(LiveViewService.Message(k, x.Name)) ? "Copied the link with one sentence and when it ends." : "The message could not be copied.", false); });
            msg.Outline = true;
            msg.AutoWidth();
            string meta = "Link " + k.Id + " · ends " + LiveViewLinks.ShortTime(k.ExpiresUtc) + " · opens in " + (sView.Selected == 1 ? "Technical" : "Simple") + (k.Note.Length > 0 ? " · " + k.Note : "")
                + "\n" + LiveViewService.Notice(x.Name, k.ExpiresUtc, true);
            l.Add(new LiveLinkCard("Link ready for " + (target.Device ?? "this device"), LiveViewLink.Masked(k.Link), meta, copy, msg));
        }

        void Others(List<Control> l)
        {
            List<LiveLink> others = target.LiveId == null ? new List<LiveLink>() : x.Links.ForDevice(target.LiveId, DateTime.UtcNow, x.KnownPolicies);
            if (made != null) others.RemoveAll(delegate (LiveLink k) { return k.Id == made.Id; });
            if (others.Count == 0) return;
            LiveLink o = others[0];
            FlatButton again = SmallButton("Copy again", delegate { note.Say(Menus.Copy(o.Link) ? "Copied link " + o.Id + " again." : "The link could not be copied.", false); });
            again.Outline = true;
            again.Glyph = Glyphs.Copy;
            again.AutoWidth();
            string text = "This device has " + (others.Count == 1 ? "1 other active link" : others.Count + " other active links") + " (made " + LiveViewLinks.ShortDate(o.CreatedUtc) + ", ends " + LiveViewLinks.ShortDate(o.ExpiresUtc) + (o.Note.Length > 0 ? ", " + o.Note : "") + ").";
            l.Add(Row(Glyphs2.Clock, "Other links", text, again));
        }

        void SignInAzure(bool thenMake)
        {
            if (busy && pending != null) { ShowCode(pending); return; }
            if (busy) return;
            WebSignIn s = SignIns.Get(web, Arm.ClientId, x.Customer.Tenant, Arm.Scope);
            armIn = s;
            SignIn(s, delegate (string text) { armText = text; }, null, thenMake ? (Action)delegate { BeginInvoke((MethodInvoker)delegate { Make(); }); } : null, delegate { armText = ""; armIn = null; });
        }

        LiveViewAccount Account()
        {
            if (demo) return x.DemoAccount;
            Arm arm = new Arm(web, armIn.Token);
            LiveViewAccount a = LiveViewService.Open(arm, x.Place.Account);
            LiveViewUi.ForNames(a, x.Name);
            try { firewall = LiveViewAccess.Firewall(arm, a.Id); } catch (Exception) { }
            return a;
        }

        void Make()
        {
            if (busy || made != null) return;
            if (!Signed) { SignInAzure(true); return; }
            int hours = Hours;
            string view = sView.Selected == 1 ? "t" : "s";
            string text = tNote.Text;
            LiveLink k = null;
            Work("Making the link...", delegate
            {
                LiveViewAccount a = Account();
                try
                {
                    k = LiveViewService.DeviceLink(web, a, x.Config, target, hours, view, text, x.Links, x.Page, DateTime.UtcNow);
                    x.KnownPolicies = new List<string>(LiveViewAccess.Policies(web, a.Own(), DateTime.UtcNow).Names());
                }
                finally { a.Key = ""; }
            }, delegate
            {
                made = k;
                x.SaveLinks();
                note.Say("The link is ready. It works within 30 seconds." + (k.PageWarning != null ? " " + k.PageWarning : ""), k.PageWarning != null);
            }, null);
        }
    }

    public sealed partial class MainForm
    {
        FlatButton bLiveShare;

        void BuildLiveShareButton()
        {
            bLiveShare = SupportButton("Share live view", Glyphs2.Sync, delegate { ShareLiveView(); });
            bLiveShare.Visible = false;
            Tip(bLiveShare, "Make a link to a web page that follows this device live, for the user, a colleague or the service desk. No TrackVice needed to open it.");
        }

        bool LiveShareShown()
        {
            return Features.LiveView && DiagnosticsButtonShown();
        }

        // Share live view... for the device in the window: only for a device with the TrackVice agent of a customer.
        void ShareLiveView()
        {
            Telemetry.Count("live_share");
            Engine e = engine;
            AgentFeed feed = e == null ? null : e.Remote as AgentFeed;
            if (feed == null) { Status("Share live view is there for devices with the TrackVice agent. Open one from Devices > Devices with the TrackVice agent."); return; }
            bool demo = feed.Store is DemoAgentStore;
            Customer c = demo ? null : CustomerUi.Book.Find(watchedCustomer);
            if (!demo && c == null) { Status("Choose the customer of this device first: live view is set up per customer."); return; }
            LiveShareTarget t = new LiveShareTarget();
            t.Sid = DiagnosticsRequest.SessionIdOf(feed.Blob);
            t.Device = e.S.Computer;
            t.LiveId = e.S.GetInfo(Agent.LiveIdInfo);
            t.AgentVersion = e.S.AppVersion;
            LiveViewContext ctx = demo ? LiveViewContext.ForDemo(true) : LiveViewContext.For(c);
            if (!demo)
            {
                UpdateLocation place = UpdateLocations.For(UpdatePlacesUi.Build(), c.Name);
                if (place != null) ctx.Published = place.PublishedVersion;
            }
            string after;
            using (LiveShareDialog d = new LiveShareDialog(theme, ctx, t))
            {
                d.ShowDialog(this);
                after = d.After;
            }
            if (after == LiveShareDialog.OpenCustomer && !demo) OpenLiveView(c);
            else if (after == LiveShareDialog.OpenPublish && !demo) using (PublishDialog p = PublishDialog.ForCustomer(theme)) p.ShowDialog(this);
        }
    }
}
