namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Security.Cryptography;
    using System.Windows.Forms;

    // Customers > Live view...: turn live view on or off for a customer, choose what viewers see, share all devices, and
    // see and stop the links made on this PC.
    sealed class LiveViewCustomerDialog : GuideForm
    {
        public const string Shot = "liveview";
        readonly LiveViewContext x;
        readonly Segmented sUser, sDevice, sDetails, sDays;
        readonly TextBox tOrg, tBy, tNote;
        readonly ThemedField fOrg, fBy, fNote;
        readonly FlatButton bOn, bOff, bArm, bSave, bSlotA, bSlotB, bStopDevices, bStopAll, bUpload, bCheck;
        List<CheckLine> checkLines;
        WebSignIn armIn;
        string armText = "", saveText = "", statusText = "";
        LiveLink made;
        List<string> done;
        SectionTitle linksTitle, shareTitle;

        public LiveViewCustomerDialog(Theme t, LiveViewContext ctx) : base("Live view: " + ctx.Name, t, ctx.Web, ctx.Demo)
        {
            x = ctx;
            Size = new Size(Dpi.S(860), Dpi.S(760));
            LiveViewConfig cfg = x.Config ?? LiveViewConfig.New(x.Name);
            sUser = Kept(new Segmented("Hidden", "First name", "Full name"));
            sUser.Selected = cfg.User == "full" ? 2 : cfg.User == "first" ? 1 : 0;
            sUser.AccessibleName = "User names";
            sDevice = Kept(new Segmented("Shown", "Replaced by a code"));
            sDevice.Selected = cfg.Device == "hash" ? 1 : 0;
            sDevice.AccessibleName = "Device names";
            sDetails = Kept(new Segmented("Off", "On"));
            sDetails.Selected = cfg.Details == "on" ? 1 : 0;
            sDetails.AccessibleName = "Finding details";
            tOrg = Field(260, false);
            tOrg.Text = cfg.Org ?? "";
            tOrg.MaxLength = LiveViewContract.CapOrg;
            tOrg.AccessibleName = "Organization name";
            tBy = Field(260, false);
            tBy.Text = cfg.SharedBy ?? "";
            tBy.MaxLength = LiveViewContract.CapSharedBy;
            tBy.AccessibleName = "Shared by";
            fOrg = Kept(new ThemedField(tOrg, 260));
            fBy = Kept(new ThemedField(tBy, 260));
            sDays = Kept(new Segmented("1 day", "7 days", "30 days"));
            sDays.Selected = 1;
            sDays.AccessibleName = "Link ends after";
            tNote = Field(260, false);
            tNote.MaxLength = LiveViewContract.CapNote;
            tNote.AccessibleName = "Note";
            fNote = Kept(new ThemedField(tNote, 260));
            bOn = Button("Turn on live view…", delegate { TurnOn(); });
            bOn.Primary = true;
            bOn.AutoWidth();
            bCheck = Button("Check", delegate { Check(); });
            bCheck.Outline = true;
            bCheck.AutoWidth();
            bOff = Button("Turn off…", delegate { TurnOff(); });
            bOff.Outline = true;
            bOff.AutoWidth();
            bArm = Button("Sign in", delegate { SignInAzure(null); });
            bSave = Button("Save", delegate { SaveSettings(); });
            bSlotA = Button("Make link", delegate { ShareAll("a"); });
            bSlotB = Button("Make link", delegate { ShareAll("b"); });
            bStopDevices = Button("Stop all device links…", delegate { StopDevices(null); });
            bStopDevices.Outline = true;
            bStopDevices.AutoWidth();
            bStopAll = Button("Stop all live links…", delegate { StopAll(); });
            bStopAll.Outline = true;
            bStopAll.AutoWidth();
            bUpload = Button("New live upload link…", delegate { NewUpload(); });
            bUpload.Outline = true;
            bUpload.AutoWidth();
            Add(body);
            Rebuild();
        }

        // --page liveview --select stop: the window that asks which device links to sign again.
        public static Form StopShot(Theme t)
        {
            LiveViewContext x = LiveViewContext.ForDemo(true);
            List<LiveLink> active = x.Links.Links.FindAll(delegate (LiveLink k) { return k.IsDevice && k.StateAt(DateTime.UtcNow, null) == LiveLinkState.Active; });
            LiveShareTarget tg = new LiveShareTarget();
            tg.Sid = "4c2d8e1f0a9b7c6d5e4f3a2b1c0d9e8f"; tg.Device = "CONTOSO-LT0399"; tg.LiveId = "a71c0e5d9b2f4a6c8e1d3b5f7a9c2e4d";
            active.Add(LiveViewService.DeviceLink(x.Web, x.DemoAccount, x.Config, tg, 168, "t", "Field engineer, Oslo office", x.Links, null, DateTime.UtcNow.AddHours(-2)));
            return new LiveStopDialog(t, x.Name, active[0], active);
        }

        public static LiveViewCustomerDialog ForShot(Theme t, string select)
        {
            LiveViewCustomerDialog d = new LiveViewCustomerDialog(t, LiveViewContext.ForDemo(select != "off"));
            if (select == "links" || select == "stop") d.Shown += delegate { d.ScrollToChild(d.linksTitle); };
            if (select == "share") d.Shown += delegate { d.tNote.Text = "Service desk wall"; d.ShareAll("b"); d.ScrollToChild(d.shareTitle); };
            return d;
        }

        bool Signed
        {
            get { return demo || (armIn != null && armIn.SignedIn); }
        }

        bool On
        {
            get { return x.Customer.LiveOn; }
        }

        protected override void Build(List<Control> l)
        {
            l.Add(new SectionTitle("Live view · " + x.Name));
            if (x.Place.Later)
            {
                l.Add(new StatusCard(StatusCard.Kinds.Note, Features.ComingLater, Features.LiveHostedLater));
                return;
            }
            if (!x.Place.Usable)
            {
                l.Add(new StatusCard(StatusCard.Kinds.Note, "Live view is not available for " + x.Name, x.Place.Problem(x.Name)));
                return;
            }
            DateTime now = DateTime.UtcNow;
            if (On)
            {
                l.Add(new StatusCard(StatusCard.Kinds.Good, "Live view is on for " + x.Name,
                    (statusText.Length > 0 ? statusText + " " : "") + "Each agent writes a short summary of its deployment to " + LiveViewContract.LiveContainer + " in " + x.Place.Account + ". Summaries are deleted " + Retention.LiveDays(x.Customer) + " days after their last change (Keep data). An agent that is not updated yet starts once it is.", bCheck, bOff));
                if (checkLines != null)
                    foreach (CheckLine c in checkLines)
                    {
                        Control act = null;
                        if (c.ActionId == LiveViewCheck.DoPage) { FlatButton rp = SmallButton(c.Action, delegate { ReplacePage(); }); rp.Primary = c.Level == CheckLevel.Bad; rp.Outline = !rp.Primary; rp.AutoWidth(); act = rp; }
                        SettingRow r = Row(c.Level == CheckLevel.Good ? Glyphs.Shield : Glyphs.Info, SetupCheck.LevelText(c.Level) + " · " + c.Title, c.Detail, act);
                        r.Marked = c.Level == CheckLevel.Bad || c.Level == CheckLevel.Warn;
                        l.Add(r);
                    }
            }
            else
            {
                string desc = statusText.Length > 0 ? statusText : "Share a web page that follows a device, or every device of " + x.Name + ", live. Turning it on makes two private containers in " + x.Place.Account + ", adds a rule that deletes summaries after " + Retention.LiveDays(x.Customer) + " days, publishes the page and tells the agents in a signed " + LiveViewSettings.Name + ". Your data stays in the customer's storage.";
                l.Add(new StatusCard(StatusCard.Kinds.Note, "Live view is off for " + x.Name, desc, bOn));
            }
            if (done != null) foreach (string d in done) l.Add(Row(Glyphs.Shield, "Done", d + ".", null));
            if (!demo)
            {
                bool signed = Signed;
                bArm.Text = signed ? "Signed in" : pending != null && armIn != null ? PendingLabel : "Sign in";
                bArm.Enabled = !signed;
                bArm.AutoWidth();
                l.Add(Row(Glyphs2.Sync, "Sign in to the customer's Azure", armText.Length > 0 ? armText : "Turning on, making and stopping links sign with the account key of " + x.Place.Account + ", read for the moment and not kept. Needs Storage Account Contributor on it.", bArm));
            }

            l.Add(new SectionTitle("What viewers see"));
            l.Add(Row(Glyphs2.People, "User names", "Hidden by default. First name shows \"Anna\", full name the display name. Never the sign-in name or e-mail.", sUser));
            l.Add(Row(Glyphs2.Device, "Device names", "Replaced by a code such as \"Device 7F3A9C1B\" for customers whose device names hold user names.", sDevice));
            l.Add(Row(Glyphs.Info, "Finding details", "Off: what went wrong and what to do. On: also the longer text of each finding, cleaned. Log lines and command lines are never shared.", sDetails));
            l.Add(Row(Glyphs.Shield, "Organization name", "Shown at the top of the page.", fOrg));
            l.Add(Row(Glyphs.Shield, "Shared by", "Shown in the footer, such as \"Contoso IT Service Desk\".", fBy));
            if (!On) return;
            bSave.Outline = true;
            l.Add(Row(Glyphs.Save, "Save", saveText.Length > 0 ? saveText : "Publishes " + LiveViewSettings.Name + " again, signed with this PC's update key. Agents follow within 10 minutes; summaries already written change with their next write.", bSave));

            shareTitle = new SectionTitle("Share all devices");
            l.Add(shareTitle);
            l.Add(Row(Glyphs2.Clock, "Link ends after", "Two links to all devices can work at once. Each can be stopped by itself.", sDays));
            l.Add(Row(Glyphs.Save, "Note", "For you, such as where the link is shown. It stays on this PC.", fNote));
            if (made != null && !made.IsDevice) Card(l, made);
            SlotRow(l, "a", bSlotA, now);
            SlotRow(l, "b", bSlotB, now);

            linksTitle = new SectionTitle("Active links");
            l.Add(linksTitle);
            List<LiveLink> active = new List<LiveLink>(), ended = new List<LiveLink>();
            foreach (LiveLink k in x.Links.Links)
            {
                if (k.StateAt(now, x.KnownPolicies) == LiveLinkState.Active) active.Add(k);
                else if ((k.EndedUtc ?? k.ExpiresUtc) > now.AddDays(-2)) ended.Add(k);
            }
            if (active.Count == 0) l.Add(Row(Glyphs.Info, "No active links", "Links you make on this PC show here, with Copy again and Stop.", null));
            foreach (LiveLink k in active) l.Add(LinkRow(k, now));
            if (ended.Count > 0)
            {
                l.Add(new SectionTitle("Ended in the last 2 days"));
                foreach (LiveLink k in ended) l.Add(LinkRow(k, now));
            }
            l.Add(Row(Glyphs.Shield, "Stop links", "Device links stop as a group: every device link of " + x.Name + " stops, and you can sign the ones you still need again. Links to all devices stop one slot at a time. Stopped links say \"This link was turned off\" within 30 seconds.", new ButtonStrip(bStopDevices, bStopAll)));
            l.Add(Row(Glyphs2.Sync, "Upload link of the agents", "Makes a new link for the agents to write the live view with, and publishes it in " + LiveViewSettings.Name + ". Agents use it within 10 minutes; for those minutes their writes are refused.", bUpload));
            l.Add(Row(Glyphs.Info, "Links made on other PCs", "Links made on other PCs are not listed. Stop all device links or a customer slot to be sure.", null));
        }

        void SlotRow(List<Control> l, string slot, FlatButton b, DateTime now)
        {
            LiveLink have = x.Links.Slot(slot, now, x.KnownPolicies);
            b.Text = have == null ? "Make link" : "Replace…";
            b.Primary = have == null && slot == "a";
            b.Outline = !b.Primary;
            b.AutoWidth();
            string desc = have == null ? "Empty. Make link signs a link to every device of " + x.Name + "."
                : "Link " + have.Id + (have.Note.Length > 0 ? ", \"" + have.Note + "\"" : "") + ", made " + LiveViewLinks.ShortDate(have.CreatedUtc) + ", ends " + LiveViewLinks.ShortTime(have.ExpiresUtc) + ". Replace stops it and makes a new one.";
            l.Add(Row(Glyphs2.Apps, "Slot " + slot.ToUpperInvariant() + " · all devices", desc, b));
        }

        SettingRow LinkRow(LiveLink k, DateTime now)
        {
            LiveLinkState st = k.StateAt(now, x.KnownPolicies);
            string state = st == LiveLinkState.Active ? "Active" : st == LiveLinkState.Expired ? "Expired" : "Stopped";
            string desc = state + " · made " + LiveViewLinks.ShortDate(k.CreatedUtc) + " · " + (st == LiveLinkState.Expired ? "ended " : "ends ") + LiveViewLinks.ShortTime(k.ExpiresUtc) + (k.Note.Length > 0 ? " · " + k.Note : "") + (k.Old ? " · made while the agent was older" : "");
            Control acc = null;
            if (st == LiveLinkState.Active)
            {
                LiveLink link = k;
                FlatButton copy = SmallButton("Copy again", delegate { note.Say(Menus.Copy(link.Link) ? "Copied link " + link.Id + "." : "The link could not be copied.", false); });
                copy.Outline = true;
                copy.Glyph = Glyphs.Copy;
                copy.AutoWidth();
                FlatButton stop = SmallButton(link.IsDevice ? "Stop device links…" : "Stop…", delegate { if (link.IsDevice) StopDevices(link); else StopSlot(link); });
                stop.Outline = true;
                stop.AutoWidth();
                stop.AccessibleDescription = link.IsDevice ? "Stops every device link of " + x.Name : "Stops this link only";
                acc = new ButtonStrip(copy, stop);
            }
            SettingRow r = Row(k.IsDevice ? Glyphs2.Device : Glyphs2.Apps, k.Id + " · " + k.ScopeText, desc, acc);
            r.AccessibleName = "Link " + k.Id + ", " + k.ScopeText + ", " + state;
            return r;
        }

        void Card(List<Control> l, LiveLink k)
        {
            FlatButton copy = SmallButton("Copy link", delegate { note.Say(Menus.Copy(k.Link) ? "Copied the link." : "The link could not be copied.", false); });
            copy.Primary = true;
            copy.Glyph = Glyphs.Copy;
            copy.AutoWidth();
            copy.Width += Dpi.S(8);
            FlatButton msg = SmallButton("Copy as message", delegate { note.Say(Menus.Copy(LiveViewService.Message(k, x.Name)) ? "Copied the link with one sentence and when it ends." : "The message could not be copied.", false); });
            msg.Outline = true;
            msg.AutoWidth();
            string meta = "Link " + k.Id + " · slot " + (k.Slot ?? "a").ToUpperInvariant() + " · ends " + LiveViewLinks.ShortTime(k.ExpiresUtc) + (k.Note.Length > 0 ? " · " + k.Note : "") + "\n" + LiveViewService.Notice(x.Name, k.ExpiresUtc, false);
            l.Add(new LiveLinkCard("Link ready for all devices of " + x.Name, LiveViewLink.Masked(k.Link), meta, copy, msg));
        }

        // ---- actions ----

        void SignInAzure(Action then)
        {
            if (busy && pending != null) { ShowCode(pending); return; }
            if (busy) return;
            WebSignIn s = SignIns.Get(web, Arm.ClientId, x.Customer.Tenant, Arm.Scope);
            armIn = s;
            SignIn(s, delegate (string text) { armText = text; }, null, then == null ? null : (Action)delegate { BeginInvoke((MethodInvoker)delegate { then(); }); }, delegate { armText = ""; armIn = null; });
        }

        // Runs a step with the account key, signing in first when needed. The key is forgotten when the step ends.
        void WithKey(string doing, Action<Arm, LiveViewAccount> job, Action finished)
        {
            if (busy) return;
            if (!Signed) { SignInAzure(delegate { WithKey(doing, job, finished); }); return; }
            Work(doing, delegate
            {
                Arm arm = demo ? new Arm(web, delegate { return "demo"; }) : new Arm(web, armIn.Token);
                LiveViewAccount a = demo ? Copy(x.DemoAccount) : LiveViewService.Open(arm, x.Place.Account);
                if (!demo) LiveViewUi.ForNames(a, x.Name);
                try
                {
                    job(arm, a);
                    try { x.KnownPolicies = LiveViewAccess.Policies(web, a.Own(), DateTime.UtcNow).Names(); } catch (Exception) { }
                }
                finally { a.Key = ""; }
            }, delegate
            {
                x.Links.Clean(DateTime.UtcNow, x.KnownPolicies);
                x.SaveLinks();
                if (finished != null) finished();
            }, null);
        }

        static LiveViewAccount Copy(LiveViewAccount a)
        {
            LiveViewAccount c = new LiveViewAccount();
            c.Name = a.Name;
            c.BlobEndpoint = a.BlobEndpoint;
            c.Key = a.Key;
            c.Id = a.Id;
            return c;
        }

        LiveViewConfig Chosen()
        {
            LiveViewConfig c = (x.Config ?? LiveViewConfig.New(x.Name)).Copy();
            c.User = sUser.Selected == 2 ? "full" : sUser.Selected == 1 ? "first" : "hide";
            c.Device = sDevice.Selected == 1 ? "hash" : "show";
            c.Details = sDetails.Selected == 1 ? "on" : "off";
            c.Org = LiveViewText.Clean(tOrg.Text, LiveViewContract.CapOrg);
            c.SharedBy = LiveViewText.Clean(tBy.Text, LiveViewContract.CapSharedBy);
            c.History = x.HistoryText();
            return c;
        }

        void TurnOn()
        {
            if (!demo && MessageBox.Show(this, "Turn on live view for " + x.Name + "?\n\nIn " + x.Place.Account + " TrackVice makes the private containers " + LiveViewContract.LiveContainer + " and " + LiveViewContract.WebContainer + ", adds access policies and the lifecycle rule " + LiveViewContract.RuleName + " (summaries deleted after " + Retention.LiveDays(x.Customer) + " days), publishes the page and a signed " + LiveViewSettings.Name + ". Agents 2.8 and newer then write a short summary of their deployment.", "Turn on live view", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            LiveViewConfig cfg = Chosen();
            LiveViewTurnOn r = null;
            WithKey("Turning on live view...", delegate (Arm arm, LiveViewAccount a)
            {
                using (RSACryptoServiceProvider key = x.Key())
                    r = LiveViewService.TurnOn(arm, web, a, x.Place, cfg, key, x.Links, x.Page, x.Name, DateTime.UtcNow, delegate (string s) { Ui(delegate { note.Say(s, false); }); }, Retention.LiveDays(x.Customer));
            }, delegate
            {
                x.Customer.Live = cfg;
                x.SaveConfig();
                x.Upload = r.Upload;
                x.PageUrl = r.PageUrl;
                done = r.Done;
                statusText = r.Firewall != null ? r.Firewall : "";
                note.Say("Live view is on. Links work within 30 seconds.", false);
            });
        }

        // Reads the containers, policies, cleanup rule, firewall and page with the account key. Changes nothing.
        void Check()
        {
            List<CheckLine> got = new List<CheckLine>();
            WithKey("Checking live view in " + x.Place.Account + "...", delegate (Arm arm, LiveViewAccount a)
            {
                DateTime now = DateTime.UtcNow;
                OwnStorage own = a.Own();
                LiveViewPolicies p = LiveViewAccess.Policies(web, own, now);
                got.Add(LiveViewCheck.StorageLine(p));
                bool? cleanup = null;
                try { cleanup = LiveViewAccess.HasCleanup(arm, a.Id); } catch (Exception) { }
                got.Add(LiveViewCheck.CleanupLine(cleanup));
                CheckLine fw = null;
                try { fw = LiveViewCheck.FirewallLine(LiveViewAccess.Firewall(arm, a.Id)); } catch (Exception) { }
                if (fw != null) got.Add(fw);
                byte[] page = x.Page ?? new byte[0];
                if (p.Page != null)
                {
                    try
                    {
                        string actual;
                        LivePageState st = LiveViewPage.Fetch(web, LiveViewSas.PageUrl(a.BlobEndpoint, a.Name, p.Page, a.Key), out actual);
                        got.Add(LiveViewCheck.PageLine(st.There, actual, st.Sha256, st.Version, LiveViewPage.Sha256(page), LiveViewPage.VersionOf(page), null));
                    }
                    catch (Exception ex) { got.Add(LiveViewCheck.PageLine(false, null, null, null, null, null, ex)); }
                }
                byte[] file = null;
                Exception err = null;
                try { file = LiveViewPage.ReadWithLink(web, x.Place.AgentRead, LiveViewSettings.Name, LiveViewContract.MaxSettings); }
                catch (Exception ex) { err = ex; }
                got.Add(LiveViewCheck.SettingsLine(file, err, x.Place.UpdateKey, x.Place.AgentRead, x.Place.Upload, now));
            }, delegate
            {
                checkLines = got;
                note.Say(SetupCheck.Headline(got, x.Name), false);
            });
        }

        void ReplacePage()
        {
            bool done = false;
            WithKey("Publishing the page...", delegate (Arm arm, LiveViewAccount a)
            {
                done = LiveViewPage.Publish(web, a.Own(), x.Page, DateTime.UtcNow);
                LiveViewAccess.RenewPage(web, a.Own(), DateTime.UtcNow, 0);
                LiveViewNames.Write(web, a, DateTime.UtcNow);
            }, delegate { checkLines = null; note.Say(done ? "Published the page of this TrackVice." : "The page was not replaced: it says it is newer than this TrackVice. Update TrackVice on this PC. " + LiveViewPage.OffAndOn, !done); });
        }

        void TurnOff()
        {
            if (!demo && MessageBox.Show(this, "Turn off live view for " + x.Name + "?\n\nRemoved: every live view access policy, so every link stops within 30 seconds; the page. Published: " + LiveViewSettings.Name + " with live view off, so agents stop writing within 10 minutes.\nDeleted too: the names for the page. Kept: the containers and the cleanup rule, so the summaries there are deleted within " + Retention.LiveDays(x.Customer) + " days.", "Turn off live view", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;
            LiveViewConfig cfg = x.Config.Copy();
            cfg.History = "";
            List<string> lines = null;
            WithKey("Turning off live view...", delegate (Arm arm, LiveViewAccount a)
            {
                using (RSACryptoServiceProvider key = x.Key()) lines = LiveViewService.TurnOff(web, a, cfg, key, DateTime.UtcNow);
            }, delegate
            {
                x.Customer.Live = cfg;
                x.SaveConfig();
                if (!demo) x.NamesLink = null;
                done = lines;
                statusText = "";
                note.Say("Live view is off.", false);
            });
        }

        // Publishes live.json with the new choices. With the publish link of Publish agent update no sign-in is needed.
        void SaveSettings()
        {
            if (busy || !On) return;
            LiveViewConfig cfg = Chosen();
            cfg.On = true;
            string upload = x.Upload;
            string write = null;
            try { write = x.Secrets.Load(UpdateLocations.PublishSecret(x.Name)); } catch (Exception) { }
            if (string.IsNullOrEmpty(upload)) { note.Say("This PC has no live upload link for " + x.Name + ". Choose New live upload link first.", true); return; }
            Action<Arm, LiveViewAccount> withKey = delegate (Arm arm, LiveViewAccount a)
            {
                using (RSACryptoServiceProvider key = x.Key()) LiveViewService.PublishSettings(web, a.Own(), cfg, upload, key, DateTime.UtcNow);
            };
            Action finished = delegate
            {
                x.Customer.Live = cfg;
                x.SaveConfig();
                saveText = "Published at " + DateTime.Now.ToString("HH:mm") + ". " + cfg.WhatText();
            };
            if (!demo && !string.IsNullOrEmpty(write) && Stores.IsUrl(write))
            {
                Work("Publishing " + LiveViewSettings.Name + "...", delegate
                {
                    using (RSACryptoServiceProvider key = x.Key()) LiveViewService.PublishSettings(Stores.Open(write), cfg, upload, key, DateTime.UtcNow);
                }, finished, null);
                return;
            }
            WithKey("Publishing " + LiveViewSettings.Name + "...", withKey, finished);
        }

        void ShareAll(string slot)
        {
            LiveLink have = x.Links.Slot(slot, DateTime.UtcNow, x.KnownPolicies);
            if (have != null && !demo && MessageBox.Show(this, "Replace the link in slot " + slot.ToUpperInvariant() + " (made " + LiveViewLinks.ShortDate(have.CreatedUtc) + (have.Note.Length > 0 ? ", \"" + have.Note + "\"" : "") + ")? It stops within 30 seconds.", "Share all devices", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            int days = LiveViewContract.CustomerDays[Math.Max(0, Math.Min(2, sDays.Selected))];
            string text = tNote.Text;
            LiveLink k = null;
            WithKey("Making the link...", delegate (Arm arm, LiveViewAccount a)
            {
                k = LiveViewService.CustomerLink(web, a, slot, days, text, x.Links, x.Page, DateTime.UtcNow);
            }, delegate
            {
                made = k;
                tNote.Text = "";
                note.Say("The link is ready. It works within 30 seconds." + (k.PageWarning != null ? " " + k.PageWarning : ""), k.PageWarning != null);
            });
        }

        void StopSlot(LiveLink k)
        {
            if (!demo && MessageBox.Show(this, "Stop link " + k.Id + " to all devices of " + x.Name + "? It says \"This link was turned off\" within 30 seconds. The other slot keeps working.", "Stop link", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            string slot = k.Slot ?? "a";
            WithKey("Stopping the link...", delegate (Arm arm, LiveViewAccount a) { LiveViewService.StopSlot(web, a, slot, x.Links, DateTime.UtcNow); },
                delegate { if (made != null && made.Id == k.Id) made = null; note.Say("Link " + k.Id + " is stopped. It stops working within 30 seconds.", false); });
        }

        // Stopping a device link stops every device link: the dialog lists the others to sign again.
        void StopDevices(LiveLink first)
        {
            DateTime now = DateTime.UtcNow;
            List<LiveLink> active = x.Links.Links.FindAll(delegate (LiveLink k) { return k.IsDevice && k.StateAt(now, x.KnownPolicies) == LiveLinkState.Active; });
            List<string> again;
            using (LiveStopDialog d = new LiveStopDialog(theme, x.Name, first, active))
            {
                if (!demo && d.ShowDialog(this) != DialogResult.OK) return;
                again = demo ? new List<string>() : d.Again;
            }
            List<LiveLink> reissued = null;
            WithKey("Stopping all device links...", delegate (Arm arm, LiveViewAccount a)
            {
                reissued = LiveViewService.StopDeviceLinks(web, a, x.Links, again, DateTime.UtcNow);
            }, delegate
            {
                if (reissued.Count == 0) { note.Say("Every device link of " + x.Name + " is stopped within 30 seconds.", false); return; }
                List<string> lines = new List<string>();
                foreach (LiveLink k in reissued) lines.Add(k.Device + ": " + k.Link);
                bool ok = Menus.Copy(string.Join("\r\n", lines.ToArray()));
                note.Say("Every device link stopped. " + reissued.Count + (reissued.Count == 1 ? " link was" : " links were") + " signed again with the same ID and end" + (ok ? ", and copied: send them again." : "."), false);
            });
        }

        void StopAll()
        {
            if (!demo && MessageBox.Show(this, "Stop every live link of " + x.Name + "? Device links and both links to all devices stop within 30 seconds. Live view stays on, and new links can be made at once.", "Stop all live links", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;
            WithKey("Stopping every live link...", delegate (Arm arm, LiveViewAccount a) { LiveViewService.StopAll(web, a, x.Links, DateTime.UtcNow); },
                delegate { made = null; note.Say("Every live link of " + x.Name + " stops within 30 seconds.", false); });
        }

        void NewUpload()
        {
            if (!demo && MessageBox.Show(this, "Make a new upload link for the agents of " + x.Name + "? The old one stops at once; agents get the new one with " + LiveViewSettings.Name + " within 10 minutes and skip their live writes until then.", "New live upload link", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            LiveViewConfig cfg = x.Config.Copy();
            cfg.History = x.HistoryText();
            string link = null;
            WithKey("Making a new upload link...", delegate (Arm arm, LiveViewAccount a)
            {
                using (RSACryptoServiceProvider key = x.Key()) link = LiveViewService.NewUpload(web, a, cfg, key, x.Links, DateTime.UtcNow);
            }, delegate
            {
                x.Upload = link;
                x.Customer.Live = cfg;
                x.SaveConfig();
                note.Say("New upload link published. Agents use it within 10 minutes.", false);
            });
        }
    }

    // Stop all device links: which of this PC's active device links to sign again, with the same ID and end.
    sealed class LiveStopDialog : Form
    {
        readonly List<CheckBox> boxes = new List<CheckBox>();

        public LiveStopDialog(Theme t, string customer, LiveLink first, List<LiveLink> active)
        {
            Text = "Stop all device links";
            Font = Fonts.Ui;
            Icon = Program.AppIcon();
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = MaximizeBox = false;
            ShowInTaskbar = false;
            BackColor = t.Bg;
            ForeColor = t.Text;
            int pad = Dpi.S(20), w = Dpi.S(560);
            Label head = new Label();
            head.Text = "Every device link of " + customer + " stops within 30 seconds" + (first != null ? ", also " + first.Id + " (" + first.Device + ")" : "") + ".\nTick the links that should keep working: TrackVice signs them again with the same ID and end, and copies them for you to send again.";
            head.Font = Fonts.Ui;
            head.ForeColor = t.Text;
            head.Location = new Point(pad, pad);
            head.Size = new Size(w - 2 * pad, Draw.WrapHeight(head.Text, Fonts.Ui, w - 2 * pad) + Dpi.S(6));
            Controls.Add(head);
            int y = head.Bottom + Dpi.S(10);
            foreach (LiveLink k in active)
            {
                CheckBox c = new CheckBox();
                c.Text = k.Id + " · " + k.Device + " · ends " + LiveViewLinks.ShortTime(k.ExpiresUtc) + (k.Note.Length > 0 ? " · " + k.Note : "");
                c.Checked = first == null || k.Id != first.Id;
                c.Tag = k.Id;
                c.AutoSize = false;
                c.ForeColor = t.Text;
                c.BackColor = t.Bg;
                c.FlatStyle = FlatStyle.Flat;
                c.Location = new Point(pad, y);
                c.Size = new Size(w - 2 * pad, Dpi.S(26));
                Controls.Add(c);
                boxes.Add(c);
                y += Dpi.S(28);
            }
            if (active.Count == 0)
            {
                Label none = new Label();
                none.Text = "This PC has no other active device links.";
                none.ForeColor = t.Text2;
                none.Location = new Point(pad, y);
                none.AutoSize = true;
                Controls.Add(none);
                y += Dpi.S(28);
            }
            FlatButton ok = new FlatButton("Stop device links", null);
            ok.Primary = true;
            ok.AutoWidth();
            ok.ApplyTheme(t);
            ok.Click += delegate { DialogResult = DialogResult.OK; Close(); };
            FlatButton cancel = new FlatButton("Cancel", null);
            cancel.Outline = true;
            cancel.AutoWidth();
            cancel.ApplyTheme(t);
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            y += Dpi.S(12);
            cancel.Location = new Point(w - pad - cancel.Width, y);
            ok.Location = new Point(cancel.Left - Dpi.S(8) - ok.Width, y);
            Controls.Add(ok);
            Controls.Add(cancel);
            ClientSize = new Size(w, y + ok.Height + pad);
            Draw.Follow(this, delegate { return t; });
        }

        public List<string> Again
        {
            get
            {
                List<string> l = new List<string>();
                foreach (CheckBox c in boxes) if (c.Checked) l.Add((string)c.Tag);
                return l;
            }
        }
    }

    public sealed partial class MainForm
    {
        // Customers > Live view... for a customer.
        void OpenLiveView(Customer c)
        {
            Telemetry.Count("live_view");
            if (c == null) { Status("Choose a customer first: live view is set up per customer."); return; }
            using (LiveViewCustomerDialog d = new LiveViewCustomerDialog(theme, LiveViewContext.For(c))) d.ShowDialog(this);
        }
    }
}
