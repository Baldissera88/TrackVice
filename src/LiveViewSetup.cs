namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Runtime.Serialization;
    using System.Security.Cryptography;
    using System.Text;

    // TrackVice Live for one customer, as this PC keeps it in the customer book: on or off, the salt of the device IDs
    // and what viewers see. The same values are in the signed agent/live.json in the customer's storage.
    [DataContract(Name = "Live", Namespace = "")]
    public sealed class LiveViewConfig
    {
        [DataMember(Order = 1)] public bool On;
        [DataMember(Order = 2, EmitDefaultValue = false)] public string Salt;
        [DataMember(Order = 3, EmitDefaultValue = false)] public string User;
        [DataMember(Order = 4, EmitDefaultValue = false)] public string Device;
        [DataMember(Order = 5, EmitDefaultValue = false)] public string Details;
        [DataMember(Order = 6, EmitDefaultValue = false)] public string Org;
        [DataMember(Order = 7, EmitDefaultValue = false)] public string SharedBy;
        [DataMember(Order = 8, EmitDefaultValue = false)] public string Published;
        [DataMember(Order = 9, EmitDefaultValue = false)] public string Account;
        [DataMember(Order = 10, EmitDefaultValue = false)] public int Interval;
        // Not kept: the deployment history to publish with live.json (LiveViewHistory), set before publishing.
        public string History;

        public static LiveViewConfig New(string org)
        {
            LiveViewConfig c = new LiveViewConfig();
            c.Salt = LiveViewId.NewSalt();
            c.User = "hide";
            c.Device = "show";
            c.Details = "off";
            c.Org = LiveViewText.Clean(org ?? "", LiveViewContract.CapOrg);
            c.SharedBy = "";
            c.Interval = LiveViewContract.DefaultInterval;
            return c;
        }

        public LiveViewConfig Copy()
        {
            return (LiveViewConfig)MemberwiseClone();
        }

        // The values as a file or the book had them, each one allowed or put back to its default. Null for nothing.
        public static LiveViewConfig Checked(LiveViewConfig r)
        {
            if (r == null) return null;
            LiveViewConfig c = r.Copy();
            if (LiveViewId.Salt(c.Salt) == null) c.Salt = null;
            if (!LiveViewContract.In(LiveViewContract.UserModes, c.User)) c.User = "hide";
            if (!LiveViewContract.In(LiveViewContract.DeviceModes, c.Device)) c.Device = "show";
            if (!LiveViewContract.In(LiveViewContract.DetailModes, c.Details)) c.Details = "off";
            c.Org = LiveViewText.Clean(c.Org ?? "", LiveViewContract.CapOrg);
            c.SharedBy = LiveViewText.Clean(c.SharedBy ?? "", LiveViewContract.CapSharedBy);
            if (c.Interval < LiveViewContract.MinInterval || c.Interval > LiveViewContract.MaxInterval) c.Interval = LiveViewContract.DefaultInterval;
            if (c.Account != null && !StorageTrust.IsAccountName(c.Account)) c.Account = null;
            if (c.Salt == null) c.On = false;
            return c;
        }

        // The signed file for the agents: unsigned here.
        public LiveViewSettings Settings(string upload, DateTime nowUtc)
        {
            LiveViewSettings s = new LiveViewSettings();
            s.Live = On ? "on" : "off";
            s.Upload = On ? upload ?? "" : "";
            s.Salt = Salt ?? "";
            s.User = User ?? "hide";
            s.Device = Device ?? "show";
            s.Details = Details ?? "off";
            s.Interval = Interval >= LiveViewContract.MinInterval && Interval <= LiveViewContract.MaxInterval ? Interval : LiveViewContract.DefaultInterval;
            s.Org = Org ?? "";
            s.SharedBy = SharedBy ?? "";
            s.History = History ?? "";
            s.PublishedUtc = LiveViewSettings.Whole(nowUtc);
            return s;
        }

        // One line on what a viewer of a link sees.
        public string WhatText()
        {
            string user = User == "full" ? "Full user names shown." : User == "first" ? "First names shown." : "User names hidden.";
            string dev = Device == "hash" ? " Device names replaced by a code." : "";
            string det = Details == "on" ? " Finding details shown." : "";
            return "Progress, app names and error codes. " + user + dev + det + " No log lines or command lines.";
        }
    }

    // Whether live view can be used for a customer: only with customer storage, where agent/live.json and the summaries
    // stay in the customer's own Azure.
    public sealed class LiveViewPlace
    {
        public const string Customer = "customer", Hosted = "hosted", NoCode = "nocode", Other = "other";
        public string Kind = NoCode;
        public string Account, AgentRead, Upload, UpdateKey;

        public bool Usable
        {
            get { return Kind == Customer; }
        }

        public bool Later
        {
            get { return Kind == Hosted; }
        }

        public string Problem(string customer)
        {
            switch (Kind)
            {
                case Customer: return null;
                case Hosted: return Features.LiveHostedLater;
                case NoCode: return "TrackVice has no customer code for " + customer + " on this PC. Live view needs the customer's storage, which Set up a customer makes.";
                default: return "Live view works with customer storage in the customer's Azure. " + customer + " uploads elsewhere.";
            }
        }

        public static LiveViewPlace Of(string code, OwnStorage own)
        {
            LiveViewPlace p = new LiveViewPlace();
            if (string.IsNullOrEmpty(code)) return p;
            CustomerCode c;
            try { c = CustomerCode.Parse(code); }
            catch (Exception) { return p; }
            p.AgentRead = c.Agent;
            p.Upload = c.Upload;
            p.UpdateKey = c.Key;
            if (own != null && CustomerAccess.ContainerOf(own, c.Upload) != null) { p.Kind = Hosted; return p; }
            string acct = CustomerStorageRenewal.AccountOf(code, own);
            if (acct == null) { p.Kind = Other; return p; }
            p.Account = acct;
            // Advanced: the uploads in the customer's Azure, the updates read from Hosted storage. live.json would have to be
            // in Hosted storage.
            if (!string.Equals(StorageFinder.AccountOf(c.Agent), acct, StringComparison.OrdinalIgnoreCase)) { p.Kind = Hosted; return p; }
            p.Kind = Customer;
            return p;
        }
    }

    // The device a link is made for, as the window knows it from the session list.
    public sealed class LiveShareTarget
    {
        public string Sid, Device, LiveId, AgentVersion;

        // The agent wrote the live view's device ID: it is 2.8 or newer.
        public bool AgentReady
        {
            get { return LiveViewContract.Did.IsMatch(LiveId ?? ""); }
        }
    }

    public sealed class LiveViewTurnOn
    {
        public readonly List<string> Done = new List<string>();
        public string PageUrl, Upload, Firewall;
        public LiveViewPolicies Policies;
    }

    // The steps of TrackVice Live that change something in the customer's storage. Each signs in to Azure first (the
    // window does that), reads the account key for the moment, and forgets it.
    public static class LiveViewService
    {
        public const string UploadSecretPrefix = "LiveUpload.";
        public const string PageSecretPrefix = "LivePage.";

        public static string UploadSecret(string customer) { return UploadSecretPrefix + (customer ?? "").Trim(); }
        public static string PageSecret(string customer) { return PageSecretPrefix + (customer ?? "").Trim(); }
        // TrackVice's own write link for names.json (2.9.1), for the refresh in the background.
        public const string NamesSecretPrefix = "LiveNames.";
        public static string NamesSecret(string customer) { return NamesSecretPrefix + (customer ?? "").Trim(); }

        // The customer's storage account with its key, found in the subscriptions the sign-in sees.
        public static LiveViewAccount Open(Arm arm, string accountName)
        {
            AzureAccount acct = null;
            foreach (AzureSubscription s in arm.Subscriptions())
            {
                List<AzureAccount> l;
                try { l = arm.StorageAccounts(s.Id); }
                catch (SetupException) { continue; }
                foreach (AzureAccount a in l) if (string.Equals(a.Name, accountName, StringComparison.OrdinalIgnoreCase)) acct = a;
                if (acct != null) break;
            }
            if (acct == null) throw new SetupException("The storage account " + accountName + " is not in the subscriptions your account sees in this tenant. Sign in to the customer's tenant with an account that has Storage Account Contributor on it.");
            if (acct.SharedKeyOff) throw new SetupException("The storage account " + acct.Name + " does not allow storage account key access, which live view links need. Turn on Allow storage account key access under Configuration in the Azure portal.");
            string key;
            try { key = arm.Key(acct); }
            catch (SetupException ex)
            {
                if (ex.Status == 403) throw new SetupException("Your account needs Storage Account Contributor on " + acct.Name + ".", 403, ex.Code);
                throw;
            }
            LiveViewAccount o = new LiveViewAccount();
            o.Name = acct.Name;
            o.BlobEndpoint = acct.BlobEndpoint;
            o.Key = key;
            o.Id = acct.Id;
            return o;
        }

        static void Same(string publicKey, RSACryptoServiceProvider key, string customer)
        {
            if (key == null) throw new SetupException("This PC has no update signature. Update the agents makes one.");
            if (!string.Equals(UpdateKeys.PublicKey(key), (publicKey ?? "").Trim(), StringComparison.Ordinal))
                throw new SetupException("The agents of " + customer + " follow files signed with another update signature than this PC's. Turn on live view from the PC that set up " + customer + ".");
        }

        static void Step(Action<string> step, string text)
        {
            if (step != null) step(text);
        }

        // Turn on live view: containers, policies, the cleanup rule, the page and agent/live.json, in this order. Without
        // the cleanup rule nothing is published, so no summary is ever kept longer than chosen (7 or 30 days).
        public static LiveViewTurnOn TurnOn(Arm arm, IWeb web, LiveViewAccount acct, LiveViewPlace place, LiveViewConfig cfg, RSACryptoServiceProvider key, LiveViewLinks links, byte[] page, string customer, DateTime nowUtc, Action<string> step)
        {
            return TurnOn(arm, web, acct, place, cfg, key, links, page, customer, nowUtc, step, LiveViewContract.KeepDays);
        }

        // keepDays: how long summaries are kept, 7 or 30, as chosen for the customer (Retention.LiveDays).
        public static LiveViewTurnOn TurnOn(Arm arm, IWeb web, LiveViewAccount acct, LiveViewPlace place, LiveViewConfig cfg, RSACryptoServiceProvider key, LiveViewLinks links, byte[] page, string customer, DateTime nowUtc, Action<string> step, int keepDays)
        {
            if (Retention.CleanLive(keepDays) == 0) keepDays = LiveViewContract.KeepDays;
            Same(place.UpdateKey, key, customer);
            if (page == null) throw new SetupException("This TrackVice has no live view page built in.");
            LiveViewTurnOn r = new LiveViewTurnOn();
            OwnStorage own = acct.Own();
            if (cfg.Salt == null) cfg.Salt = LiveViewId.NewSalt();
            Step(step, "Checking the storage firewall...");
            if (arm != null && acct.Id.Length > 0) r.Firewall = LiveViewAccess.Firewall(arm, acct.Id);
            Step(step, "Making the containers...");
            bool a = LiveViewPage.CreateContainer(web, own, LiveViewContract.LiveContainer, nowUtc);
            bool b = LiveViewPage.CreateContainer(web, own, LiveViewContract.WebContainer, nowUtc);
            r.Done.Add((a ? "Made" : "Kept") + " the private container " + LiveViewContract.LiveContainer + ", and " + (b ? "made" : "kept") + " " + LiveViewContract.WebContainer);
            Step(step, "Setting the access policies...");
            r.Policies = LiveViewAccess.Setup(web, own, nowUtc, links.Generations, a);
            links.Seen(r.Policies);
            r.Done.Add("Access policies " + r.Policies.Up + ", " + r.Policies.Dev + ", " + r.Policies.CustA + ", " + r.Policies.CustB + " and " + r.Policies.Page);
            Step(step, "Adding the cleanup rule...");
            if (arm != null) LiveViewAccess.SetCleanup(arm, acct.Id, keepDays);
            r.Done.Add("The lifecycle rule " + LiveViewContract.RuleName + " deletes summaries " + keepDays + " days after their last change");
            Step(step, "Publishing the page...");
            bool published = LiveViewPage.Publish(web, own, page, nowUtc);
            r.PageUrl = LiveViewSas.PageUrl(acct.BlobEndpoint, acct.Name, r.Policies.Page, acct.Key);
            r.Done.Add(published ? "Published the live view page " + (LiveViewPage.VersionOf(page) ?? LiveViewContract.PageVersion)
                : "Kept the live view page in storage: it says it is newer than this TrackVice, which cannot check it. Update TrackVice on this PC");
            if (LiveViewNames.Write(web, acct, nowUtc)) r.Done.Add("Wrote " + LiveViewNames.Blob + ": the names of scripts, remediations and apps read from Intune, for the page");
            Step(step, "Publishing agent/live.json...");
            DateTime st = LiveViewSas.Start(nowUtc);
            r.Upload = LiveViewSas.Upload(acct.BlobEndpoint, acct.Name, r.Policies.Up, st, LiveViewSettings.Whole(nowUtc).AddYears(LiveViewContract.UploadYears), nowUtc, acct.Key);
            cfg.On = true;
            cfg.Account = acct.Name;
            PublishSettings(web, own, cfg, r.Upload, key, nowUtc);
            r.Done.Add("Signed and published " + LiveViewSettings.Name + ": agents 2.8 and newer start writing within 10 minutes");
            return r;
        }

        // live.json, signed with this PC's update key, written with the account key.
        public static LiveViewSettings PublishSettings(IWeb web, OwnStorage own, LiveViewConfig cfg, string upload, RSACryptoServiceProvider key, DateTime nowUtc)
        {
            LiveViewSettings s = cfg.Settings(upload, nowUtc);
            string bad = s.Problem();
            if (bad != null) throw new SetupException("The live view settings are not valid: " + bad);
            s.Sign(key);
            LiveViewPage.PutWithKey(web, own, Arm.AgentFiles, LiveViewSettings.Name, s.ToJson(), "application/json", nowUtc);
            cfg.Published = LiveViewSettings.Time(s.PublishedUtc);
            return s;
        }

        // The same with the publish link of Publish agent update, so a change of what viewers see needs no sign-in.
        public static LiveViewSettings PublishSettings(ISessionStore place, LiveViewConfig cfg, string upload, RSACryptoServiceProvider key, DateTime nowUtc)
        {
            LiveViewSettings s = cfg.Settings(upload, nowUtc);
            string bad = s.Problem();
            if (bad != null) throw new SetupException("The live view settings are not valid: " + bad);
            s.Sign(key);
            place.Put(LiveViewSettings.Name, s.ToJson(), null);
            cfg.Published = LiveViewSettings.Time(s.PublishedUtc);
            return s;
        }

        // The page when the one in storage is not this TrackVice's. True when it was published.
        public static bool EnsurePage(IWeb web, OwnStorage own, byte[] page, DateTime nowUtc)
        {
            string warning;
            return EnsurePage(web, own, page, nowUtc, out warning);
        }

        // Reads the page itself, not only what its metadata says. warning: a newer page was kept, which this TrackVice cannot
        // check. A newer page that is not even what its own metadata says was changed: no link is made to it.
        public static bool EnsurePage(IWeb web, OwnStorage own, byte[] page, DateTime nowUtc, out string warning)
        {
            LivePageState st = LiveViewPage.Read(web, own, nowUtc);
            warning = LiveViewPage.NewerNote(st, page);
            if (warning != null && st.Actual != st.Sha256)
                throw new SetupException("The live view page in storage was changed outside TrackVice, so nothing was made. It says it is newer than this TrackVice, so it is not replaced. " + LiveViewPage.OffAndOn);
            if (!LiveViewPage.NeedsUpdate(st, page)) return false;
            return LiveViewPage.Publish(web, own, page, nowUtc);
        }

        // A device link: the device's blob, read only, until expiry. A device whose agent is older gets the blob of its
        // session (o:1), which the agent writes once it has updated itself.
        public static LiveLink DeviceLink(IWeb web, LiveViewAccount acct, LiveViewConfig cfg, LiveShareTarget t, int hours, string view, string note, LiveViewLinks links, byte[] page, DateTime nowUtc)
        {
            if (Array.IndexOf(LiveViewContract.DeviceHours, hours) < 0) throw new ArgumentException("A device link lasts 8 hours, 24 hours, 3 days or 7 days.");
            OwnStorage own = acct.Own();
            LiveViewPolicies p = LiveViewAccess.Policies(web, own, nowUtc);
            if (p.Dev == null || p.Page == null) throw new SetupException("Live view is not fully set up in " + acct.Name + ". Turn on live view again: the links made before keep working.");
            links.Seen(p);
            string warning = null;
            if (page != null) EnsurePage(web, own, page, nowUtc, out warning);
            LiveViewNames.Write(web, acct, nowUtc);
            bool readers = Readers(web, own, p, nowUtc);
            bool old = !t.AgentReady;
            byte[] salt = LiveViewId.Salt(cfg.Salt);
            string did = old ? LiveViewId.ForSession(salt, LiveViewWriter.LiveSid(t.Sid)) : t.LiveId;
            DateTime exp = LiveViewSettings.Whole(nowUtc).AddHours(hours);
            LiveViewFragment f = new LiveViewFragment();
            f.Scope = "d";
            f.Id = LiveViewLink.NewId();
            f.Blob = LiveViewContract.BlobOf(did);
            f.Query = LiveViewSas.Device(acct.Name, did, p.Dev, LiveViewSas.Start(nowUtc), exp, nowUtc, acct.Key);
            f.View = view == "t" ? "t" : "s";
            f.Old = old;
            // n is a viewer parameter that a page from before 2.9.1 ignores. Only when trackvice-web has the reader.
            if (readers) f.NamesSig = LiveViewSas.Names(acct.Name, f.Query, acct.Key);
            LiveLink l = new LiveLink();
            l.Id = f.Id;
            l.Scope = "device";
            l.PageWarning = warning;
            l.Did = did;
            l.Sid = t.Sid;
            l.Device = LiveViewText.Clean(t.Device ?? "", LiveViewContract.CapDevice);
            l.Policy = p.Dev;
            l.CreatedUtc = LiveViewSettings.Whole(nowUtc);
            l.ExpiresUtc = exp;
            l.Note = LiveViewText.Clean(note ?? "", LiveViewContract.CapNote);
            l.Old = old;
            l.Link = LiveViewLink.Compose(LiveViewSas.PageUrl(acct.BlobEndpoint, acct.Name, p.Page, acct.Key), LiveViewLink.Fragment(f));
            links.Add(l);
            return l;
        }

        // A customer link in slot a or b. A slot that holds a working link is stopped first (replace).
        public static LiveLink CustomerLink(IWeb web, LiveViewAccount acct, string slot, int days, string note, LiveViewLinks links, byte[] page, DateTime nowUtc)
        {
            if (Array.IndexOf(LiveViewContract.CustomerDays, days) < 0) throw new ArgumentException("A link to all devices lasts 1, 7 or 30 days.");
            slot = slot == "b" ? "b" : "a";
            OwnStorage own = acct.Own();
            LiveViewPolicies p = LiveViewAccess.Policies(web, own, nowUtc);
            string policy = slot == "a" ? p.CustA : p.CustB;
            if (policy == null || p.Page == null) throw new SetupException("Live view is not fully set up in " + acct.Name + ". Turn on live view again.");
            links.Seen(p);
            // Before the link in the slot is stopped: a page that was changed makes no new one.
            string warning = null;
            if (page != null) EnsurePage(web, own, page, nowUtc, out warning);
            if (links.Slot(slot, nowUtc, null) != null)
            {
                policy = LiveViewAccess.StopCustomerSlot(web, own, slot[0], nowUtc, Gen(links, slot == "a" ? LiveViewAccess.CustA : LiveViewAccess.CustB));
                links.Seen(policy);
            }
            LiveViewNames.Write(web, acct, nowUtc);
            LiveViewPolicies now = LiveViewAccess.Policies(web, own, nowUtc);
            bool readers = Readers(web, own, now, nowUtc);
            DateTime exp = LiveViewSettings.Whole(nowUtc).AddDays(days);
            LiveViewFragment f = new LiveViewFragment();
            f.Scope = "c";
            f.Id = LiveViewLink.NewId();
            f.Query = LiveViewSas.Customer(acct.Name, policy, LiveViewSas.Start(nowUtc), exp, nowUtc, acct.Key);
            f.View = "t";
            if (readers && (now.CustA == policy || now.CustB == policy)) f.NamesSig = LiveViewSas.Names(acct.Name, f.Query, acct.Key);
            LiveLink l = new LiveLink();
            l.Id = f.Id;
            l.Scope = "customer";
            l.PageWarning = warning;
            l.Slot = slot;
            l.Policy = policy;
            l.CreatedUtc = LiveViewSettings.Whole(nowUtc);
            l.ExpiresUtc = exp;
            l.Note = LiveViewText.Clean(note ?? "", LiveViewContract.CapNote);
            l.Link = LiveViewLink.Compose(LiveViewSas.PageUrl(acct.BlobEndpoint, acct.Name, p.Page, acct.Key), LiveViewLink.Fragment(f));
            links.Add(l);
            return l;
        }

        // The readers of names.json on trackvice-web for these policies, made when missing (an account turned on before
        // 2.9.1). False when they cannot be: the link is made without n and the page shows IDs.
        static bool Readers(IWeb web, OwnStorage own, LiveViewPolicies p, DateTime nowUtc)
        {
            try { return LiveViewAccess.SyncReaders(web, own, nowUtc, p); }
            catch (SetupException) { return false; }
        }

        static int Gen(LiveViewLinks links, PolicyFamily f)
        {
            int n;
            return links.Generations.TryGetValue(f.Base, out n) ? n : 0;
        }

        // Stops every device link, and signs again those the person ticked: same ID, same end, new policy.
        public static List<LiveLink> StopDeviceLinks(IWeb web, LiveViewAccount acct, LiveViewLinks links, IEnumerable<string> reissue, DateTime nowUtc)
        {
            OwnStorage own = acct.Own();
            string policy = LiveViewAccess.StopDeviceLinks(web, own, nowUtc, Gen(links, LiveViewAccess.Dev));
            LiveViewPolicies p = LiveViewAccess.Policies(web, own, nowUtc);
            string pageUrl = LiveViewSas.PageUrl(acct.BlobEndpoint, acct.Name, p.Page ?? LiveViewAccess.Page.Name(1), acct.Key);
            LiveViewNames.Write(web, acct, nowUtc);
            return links.Reissue(reissue ?? new string[0], policy, pageUrl, delegate (string did, DateTime exp)
            {
                return LiveViewSas.Device(acct.Name, did, policy, LiveViewSas.Start(nowUtc), exp, nowUtc, acct.Key);
            }, Readers(web, own, p, nowUtc) ? (Func<string, string>)delegate (string query) { return LiveViewSas.Names(acct.Name, query, acct.Key); } : null, nowUtc);
        }

        public static string StopSlot(IWeb web, LiveViewAccount acct, string slot, LiveViewLinks links, DateTime nowUtc)
        {
            PolicyFamily f = slot == "b" ? LiveViewAccess.CustB : LiveViewAccess.CustA;
            string n = LiveViewAccess.StopCustomerSlot(web, acct.Own(), slot == "b" ? 'b' : 'a', nowUtc, Gen(links, f));
            links.Seen(n);
            return n;
        }

        public static LiveViewPolicies StopAll(IWeb web, LiveViewAccount acct, LiveViewLinks links, DateTime nowUtc)
        {
            LiveViewPolicies p = LiveViewAccess.StopAll(web, acct.Own(), nowUtc, links.Generations);
            links.Seen(p);
            // The stopped links can no longer read it; it goes too, and links made from now on write it again.
            try { LiveViewNames.Delete(web, acct.Own(), nowUtc); }
            catch (SetupException) { }
            return p;
        }

        // A new upload link for the agents: the old one stops, live.json gets the new one. Agents follow within 10 minutes.
        public static string NewUpload(IWeb web, LiveViewAccount acct, LiveViewConfig cfg, RSACryptoServiceProvider key, LiveViewLinks links, DateTime nowUtc)
        {
            OwnStorage own = acct.Own();
            string up = LiveViewAccess.RenewUpload(web, own, nowUtc, Gen(links, LiveViewAccess.Up));
            links.Seen(up);
            string link = LiveViewSas.Upload(acct.BlobEndpoint, acct.Name, up, LiveViewSas.Start(nowUtc), LiveViewSettings.Whole(nowUtc).AddYears(LiveViewContract.UploadYears), nowUtc, acct.Key);
            PublishSettings(web, own, cfg, link, key, nowUtc);
            LiveViewNames.Write(web, acct, nowUtc);
            return link;
        }

        // Turn off: no live or page policy, live.json says off, the page is deleted. The containers and the cleanup rule
        // stay, so what is there is deleted within 7 days.
        public static List<string> TurnOff(IWeb web, LiveViewAccount acct, LiveViewConfig cfg, RSACryptoServiceProvider key, DateTime nowUtc)
        {
            OwnStorage own = acct.Own();
            List<string> done = new List<string>();
            List<string> gone = LiveViewAccess.TurnOff(web, own, nowUtc);
            done.Add(gone.Count > 0 ? "Removed the access policies " + string.Join(", ", gone.ToArray()) + ": every live link stops within 30 seconds" : "There were no live view access policies");
            cfg.On = false;
            PublishSettings(web, own, cfg, "", key, nowUtc);
            done.Add("Published " + LiveViewSettings.Name + " with live view off: agents stop writing within 10 minutes");
            LiveViewPage.Delete(web, own, nowUtc);
            done.Add("Deleted the live view page");
            if (LiveViewNames.Delete(web, own, nowUtc)) done.Add("Deleted " + LiveViewNames.Blob + ", the names for the page");
            done.Add("Kept the containers and the cleanup rule: the summaries are deleted within 7 days");
            return done;
        }

        // What viewers would see, as the share dialog states it.
        public static string Notice(string customer, DateTime expiresUtc, bool device)
        {
            return "Anyone with this link sees " + (device ? "this device" : "every device of " + customer) + " until " + LiveViewLinks.ShortTime(expiresUtc)
                + ". The link stays in browser history." + (device ? " Stopping it stops all device links of " + customer + "." : "");
        }

        // The link and one sentence, for a chat or a mail.
        public static string Message(LiveLink l, string customer)
        {
            string what = l.IsDevice ? "the setup of " + (l.Device ?? "the PC") : "the setups of " + customer;
            return "Follow " + what + " live: " + l.Link + "\r\nThe link works until " + LiveViewLinks.ShortTime(l.ExpiresUtc) + ". Please do not forward it.";
        }
    }

    // Publish agent update and live view: the page goes to each customer with live view on before the new agent does,
    // so a newer agent never writes for an older page. Publishing the page needs the account key; account gives it for a
    // customer when a sign-in is at hand without asking, else null, and the page then follows with the next link.
    public static class LiveViewPublish
    {
        public static List<Customer> LiveCustomers(IList<UpdateLocation> places, IEnumerable<Customer> customers)
        {
            List<Customer> l = new List<Customer>();
            foreach (Customer c in customers ?? new Customer[0])
            {
                if (!c.LiveOn) continue;
                foreach (UpdateLocation p in places) if (p.Has(c.Name)) { l.Add(c); break; }
            }
            return l;
        }

        public static List<string> PagesFirst(IList<UpdateLocation> places, IEnumerable<Customer> customers, Func<Customer, LiveViewAccount> account, IWeb web, byte[] page, DateTime nowUtc)
        {
            List<string> lines = new List<string>();
            if (page == null) return lines;
            foreach (Customer c in LiveCustomers(places, customers))
            {
                LiveViewAccount a = null;
                try { a = account(c); }
                catch (Exception) { a = null; }
                if (a == null)
                {
                    lines.Add("Live view page of " + c.Name + ": not updated now, as that needs a sign-in to the customer's Azure. It is updated with the next link you make, or with Check in Customers > Live view.");
                    continue;
                }
                try
                {
                    string warning;
                    bool done = LiveViewService.EnsurePage(web, a.Own(), page, nowUtc, out warning);
                    LiveViewNames.Write(web, a, nowUtc);
                    lines.Add("Live view page of " + c.Name + ": " + (done ? "published " + (LiveViewPage.VersionOf(page) ?? LiveViewContract.PageVersion) + " before the agent." : warning ?? "already the page of this TrackVice."));
                }
                catch (Exception ex) { lines.Add("Live view page of " + c.Name + ": not updated: " + ex.Message); }
                finally { a.Key = ""; }
            }
            return lines;
        }
    }
}
