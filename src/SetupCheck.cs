namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    public enum CheckLevel { Good, Warn, Bad, Unknown }

    // One line of Check my setup: what was checked, how it went, and the one action that fixes it.
    public sealed class CheckLine
    {
        public string Id = "", Title = "", Detail = "", Action = "", ActionId = "";
        public CheckLevel Level;
        // The action changes only what the line names and needs no choice, so Fix all may run it after one question.
        public bool Safe;

        public static CheckLine Make(string id, CheckLevel level, string title, string detail, string action, string actionId)
        {
            CheckLine l = new CheckLine();
            l.Id = id;
            l.Level = level;
            l.Title = title;
            l.Detail = detail ?? "";
            l.Action = action ?? "";
            l.ActionId = actionId ?? "";
            return l;
        }
    }

    // Check my setup for a customer that exists: each check reads, nothing is changed. The window gathers the stores
    // and sign-ins and shows the lines; each line says what to do with one button.
    public static partial class SetupCheck
    {
        public const string Storage = "storage", Links = "links", Published = "published", Agents = "agents", LastDevice = "last", Script = "script", AgentLinks = "agentlinks";
        public const string Retention = "retention", StorageSettings = "storagesettings";
        // Where the uploads of a customer are, for the lines that differ by place.
        public const string PlaceOwn = "own", PlaceAzure = "azure", PlaceShare = "share", PlaceServer = "server";
        // A lifecycle rule runs about once a day and can take a day to start: old uploads are only a sign of a missing
        // rule after this many days more.
        public const int RetentionSlackDays = 3;
        // Actions the window knows.
        public const string DoSecurity = "security";
        public const string DoAgentLinks = "agentlinks", DoNewLinks = "newlinks", DoPublish = "publish", DoWizard = "wizard", DoFixScript = "fixscript", DoSignIn = "signin", DoList = "list", DoTest = "test", DoCustomerCode = "customercode", DoGetLinks = "getlinks";
        public const string Rotation = "rotation";
        // Opens Set up a customer for this customer, to add storage and the agent (3.1.5).
        public const string DoAddAgent = "addagent";
        public const string SccmOnlyTitle = "Read from the SCCM site. No agent is installed.";
        // Links are renewed in good time: two months before they stop.
        public const int LinkWarnDays = 60;
        // A customer with no device for this long is worth a look.
        public const int QuietDays = 30;

        public static string LevelText(CheckLevel l)
        {
            return l == CheckLevel.Good ? "OK" : l == CheckLevel.Warn ? "Soon" : l == CheckLevel.Bad ? "Fix" : "Not checked";
        }

        // The worst level of the lines; Unknown only when nothing could be checked.
        public static CheckLevel Overall(List<CheckLine> lines)
        {
            bool any = false, warn = false;
            foreach (CheckLine l in lines)
            {
                if (l.Level == CheckLevel.Bad) return CheckLevel.Bad;
                if (l.Level == CheckLevel.Warn) warn = true;
                if (l.Level != CheckLevel.Unknown) any = true;
            }
            return warn ? CheckLevel.Warn : any ? CheckLevel.Good : CheckLevel.Unknown;
        }

        public static string Headline(List<CheckLine> lines, string customer)
        {
            CheckLevel o = Overall(lines);
            int fix = 0, soon = 0;
            foreach (CheckLine l in lines) { if (l.Level == CheckLevel.Bad) fix++; if (l.Level == CheckLevel.Warn) soon++; }
            int notChecked = 0;
            foreach (CheckLine l in lines) if (l.Level == CheckLevel.Unknown) notChecked++;
            // Lines that could not be checked are not called good.
            if (o == CheckLevel.Good && notChecked > 0) return "Nothing to fix in what was checked; " + notChecked + (notChecked == 1 ? " line was" : " lines were") + " not checked.";
            if (o == CheckLevel.Good) return customer + " is set up well.";
            if (o == CheckLevel.Unknown) return "Nothing could be checked yet.";
            if (fix > 0) return fix + (fix == 1 ? " thing needs" : " things need") + " fixing" + (soon > 0 ? ", and " + soon + " soon." : ".");
            return soon + (soon == 1 ? " thing needs" : " things need") + " a look soon.";
        }

        // Where the devices send their progress can be read: the uploads listed. sessions is what was listed, or null
        // with the error.
        public static CheckLine StorageLine(Customer c, List<StoreEntry> sessions, Exception error)
        {
            // The link is kept, but Windows cannot decrypt it now: that is not a customer without storage.
            if (c != null && Customer.Blank(c.AgentLocation) && c.UnreadLink != null)
                return CheckLine.Make(Storage, CheckLevel.Bad, "The saved storage link cannot be read", "Windows could not decrypt the saved storage link of this customer. It is kept: start TrackVice again, or enter the link again in Edit.", "", "");
            // An SCCM server and no storage: what is read is the site, and Intune only when the customer has a tenant.
            if (c != null && Customer.Blank(c.AgentLocation) && !Customer.Blank(c.SccmServer))
                return CheckLine.Make(Storage, CheckLevel.Good, SccmOnlyTitle, "This customer has no storage and no agent: TrackVice reads what the site on " + c.SccmServer.Trim() + " reports about its task sequences"
                    + (Customer.Blank(c.Tenant) ? "" : ", and its Autopilot devices from Intune") + ". Add the agent to see every step and log line.", CustomerCards.AddAgentText, DoAddAgent);
            if (c == null || Customer.Blank(c.AgentLocation))
                return CheckLine.Make(Storage, CheckLevel.Good, CustomerCards.IntuneNote(c), "This customer has no storage and no agent: TrackVice reads its devices from Intune, a few minutes behind. Add the agent to see every step and log line.", CustomerCards.AddAgentText, DoAddAgent);
            string where = PlaceName(c.AgentLocation);
            string gone = error != null && where == "Hosted storage" ? StorageReach.Explain(error.Message, new string[] { c.AgentLocation }, null) : null;
            if (gone != null)
                return CheckLine.Make(Storage, CheckLevel.Bad, "The storage account is gone", Plain(gone) + " Devices cannot send their progress. Set up the storage again in Set up a customer; then this customer needs a new customer code.", "Set up storage again", DoWizard);
            if (error != null)
            {
                bool refused = where.StartsWith("Customer storage", StringComparison.Ordinal) && LinkRotation.ForFailure(error.Message, null, null) != null;
                return CheckLine.Make(Storage, CheckLevel.Bad, where + " cannot be read", Plain(error.Message) + (refused ? " Azure refuses the viewer link: the links may have been renewed on another PC. Get the new links in the customer code." : "") + " Devices cannot be followed until this works.", refused ? "Get the new links" : "Open the customer code", refused ? DoGetLinks : DoCustomerCode);
            }
            int n = Count(sessions);
            string shortName = where == "The file share" ? ShareStorage.ShortServer(c.AgentLocation) : null;
            if (shortName != null)
                return CheckLine.Make(Storage, CheckLevel.Warn, where + " can be read, by a short name", (n == 0 ? "No device has sent anything yet. " : n + (n == 1 ? " device has" : " devices have") + " sent their progress there. ") + ShareStorage.ShortServerWarning(shortName), "", "");
            return CheckLine.Make(Storage, CheckLevel.Good, where + " can be read", n == 0 ? "No device has sent anything yet." : n + (n == 1 ? " device has" : " devices have") + " sent their progress there.", "", "");
        }

        // What the place of the uploads is called: Hosted storage (a tv- container), Customer storage <account> (the container
        // trackvice of an account in the customer's Azure), the file share or your own web server.
        public static string PlaceName(string location)
        {
            if (string.IsNullOrEmpty(location)) return "Hosted storage";
            if (location.StartsWith("\\\\", StringComparison.Ordinal)) return "The file share";
            if (ReceiverStore.IsReceiver(location)) return "Your own web server";
            Uri u;
            if (Uri.TryCreate(location, UriKind.Absolute, out u) && u.AbsolutePath.Trim('/') == Arm.Sessions)
            {
                string a = StorageFinder.AccountOf(location);
                if (a != null) return "Customer storage " + a;
            }
            return "Hosted storage";
        }

        // The renewal of the links on another PC, as a line to fix with Get the new links.
        public static CheckLine RotationLine(RotationLook look)
        {
            if (look == null || !look.Renewed) return null;
            return CheckLine.Make(Rotation, CheckLevel.Bad, "The links were renewed on another PC", look.Line + " Get the new links to use the same ones here, then update the script in Intune.", "Get the new links", DoGetLinks);
        }

        // When the links in the customer code stop working. policies are those of the customer's place in Hosted storage,
        // or null when they could not be read (then the link itself is looked at).
        public static CheckLine LinksLine(string uploadLink, List<AccessPolicy> policies, bool canRead, DateTime nowUtc)
        {
            return LinksLine(uploadLink, policies, canRead, nowUtc, null);
        }

        // known: the end the links were signed with, as kept on this PC when they were made (LinkEnds), or null. It is
        // used when neither the policies nor the link say it, as for a customer's own storage account.
        public static CheckLine LinksLine(string uploadLink, List<AccessPolicy> policies, bool canRead, DateTime nowUtc, DateTime? known)
        {
            if (string.IsNullOrEmpty(uploadLink))
                return CheckLine.Make(Links, CheckLevel.Unknown, "The customer code", "No customer code is kept on this PC for this customer.", "Set up a customer", DoWizard);
            if (ReceiverStore.IsReceiver(uploadLink))
                return CheckLine.Make(Links, CheckLevel.Good, "The customer code has no end date", "Its upload token works until it is changed in the configuration of your web server.", "", "");
            DateTime? end = null;
            string id = PolicyOf(uploadLink);
            if (policies != null && id != null)
            {
                bool found = false;
                foreach (AccessPolicy p in policies)
                    if (p.Id == id) { found = true; end = Time(p.Expiry); }
                // Azure refuses a link whose access policy is not on the container any more, whatever its own end date says.
                if (!found)
                {
                    // A newer pair of policies is there: the links were renewed elsewhere. New links here would stop them.
                    CheckLine moved = RotationLine(LinkRotation.Look(policies, uploadLink));
                    if (moved != null) return moved;
                }
                if (!found)
                    return CheckLine.Make(Links, CheckLevel.Bad, "The customer code's access policy is gone", "The container has no access policy " + Txt.Clean(id, 64, false) + ", so Azure refuses the upload link. Devices with this code cannot send their progress. Make new links, then update the script in Intune.", "Make new links", DoNewLinks);
            }
            if (end == null) end = Time(Query(uploadLink, "se"));
            // A link with a policy has no end of its own. The end saved when the links were made is not proof that Azure
            // still accepts them (they may have been renewed or removed), so it is never the whole answer.
            if (end == null && id != null && policies == null)
            {
                bool theirs = PlaceName(uploadLink).StartsWith("Customer storage", StringComparison.Ordinal);
                string saved = known != null ? "This PC has an end date saved for the links (" + known.Value.ToString("d MMMM yyyy", CultureInfo.InvariantCulture) + "), but that does not show that Azure still accepts them. " : "";
                if (theirs)
                    return CheckLine.Make(Links, CheckLevel.Unknown, "The customer code", saved + "Sign in to the customer's Azure to check.", "Open the customer code", DoCustomerCode);
                return CheckLine.Make(Links, CheckLevel.Unknown, "The customer code", canRead
                    ? "TrackVice could not read the access policies, so it cannot tell whether Azure still accepts the links."
                    : saved + "Sign in to Azure to check.", canRead ? "" : "Sign in", canRead ? "" : DoSignIn);
            }
            if (end == null) end = known;
            if (end == null)
                return CheckLine.Make(Links, CheckLevel.Unknown, "The customer code", canRead ? "TrackVice could not tell when the code stops working." : "Sign in to Azure to see when the code stops working: the account key of Hosted storage is not kept on this PC.", canRead ? "" : "Sign in", canRead ? "" : DoSignIn);
            string day = end.Value.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);
            double days = (end.Value - nowUtc).TotalDays;
            if (days <= 0)
                return CheckLine.Make(Links, CheckLevel.Bad, "The customer code has stopped working", "It stopped on " + day + ". Devices with it cannot send their progress. Make new links, then update the script in Intune.", "Make new links", DoNewLinks);
            if (days < LinkWarnDays)
                return CheckLine.Make(Links, CheckLevel.Warn, "The customer code stops soon", "It works until " + day + ", in " + Math.Max(1, (int)days) + " days. Make new links before then, and update the script in Intune.", "Make new links", DoNewLinks);
            return CheckLine.Make(Links, CheckLevel.Good, "The customer code works", "Until " + day + ", " + (int)days + " more days. The upload and viewer links end then.", "", "");
        }

        // The links of Hosted storage that every customer code holds to find updates and Collect diagnostics requests:
        // whether they can be stopped (New agent links), when they end, and whether this customer's script in Intune
        // still holds the ones from before the last New agent links. Null for a customer whose devices do not use them.
        public static CheckLine AgentLinksLine(OwnStorage own, string code, bool staleScript, DateTime nowUtc)
        {
            if (own == null || string.IsNullOrEmpty(code)) return null;
            string agent;
            try { agent = CustomerCode.Parse(code).Agent; }
            catch (Exception) { return null; }
            if (string.IsNullOrEmpty(agent) || agent.StartsWith("\\\\", StringComparison.Ordinal)) return null;
            // A customer whose agents read updates from its own storage account does not use the links of Hosted storage.
            string at = StorageFinder.AccountOf(agent);
            if (at != null && !string.Equals(at, own.Account, StringComparison.OrdinalIgnoreCase)) return null;
            if (staleScript)
                return CheckLine.Make(AgentLinks, CheckLevel.Bad, "The script in Intune has the old agent link",
                    "Make new agent links changed the customer code on this PC. Until the script in Intune has the new one, devices that get it find no updates and no Collect diagnostics requests.", "Open the customer code", DoCustomerCode);
            double days = (own.ExpiresUtc - nowUtc).TotalDays;
            string day = own.ExpiresUtc.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);
            if (own.ExpiresUtc > DateTime.MinValue && days <= 0)
                return CheckLine.Make(AgentLinks, CheckLevel.Bad, "The agent links have stopped working", "They stopped on " + day + ": devices find no updates. Make new agent links, then update the script in Intune.", "Make new agent links", DoAgentLinks);
            if (own.ExpiresUtc > DateTime.MinValue && days < LinkWarnDays)
                return CheckLine.Make(AgentLinks, CheckLevel.Warn, "The agent links stop soon", "They work until " + day + ". Make new agent links before then, and update each customer's script in Intune.", "Make new agent links", DoAgentLinks);
            if (!own.AgentLinksRevocable)
                return CheckLine.Make(AgentLinks, CheckLevel.Warn, "The agent links cannot be stopped", "Devices find updates and diagnostics requests through them. They were made without an access policy, so a copied one works until it expires. Make new agent links makes links you can stop; then update each customer's script in Intune.", "Make new agent links", DoAgentLinks);
            return CheckLine.Make(AgentLinks, CheckLevel.Good, "The agent links can be stopped", own.ExpiresUtc > DateTime.MinValue ? "Until " + day + "." : "", "", "");
        }

        // ---------- when the links of a customer's own storage end ----------

        // The day the links in a customer code end, kept with the secrets of this PC when Set up a customer signs them in
        // the customer's own storage account: those links name an access policy, which only the account key can read.
        public static class LinkEnds
        {
            static string Name(string customer) { return "CustomerLinksEnd." + (customer ?? "").Trim(); }

            public static void Save(ISecretStore s, string customer, DateTime endUtc)
            {
                s.Save(Name(customer), endUtc.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture));
            }

            public static DateTime? Load(ISecretStore s, string customer)
            {
                DateTime t;
                string v = null;
                try { v = s.Load(Name(customer)); }
                catch (Exception) { v = null; }
                if (string.IsNullOrEmpty(v) || !DateTime.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t)) return null;
                return DateTime.SpecifyKind(t, DateTimeKind.Utc);
            }
        }

        // The place of a customer's uploads: Hosted storage (own), the customer's own Azure (azure), a share or your own web server.
        public static string PlaceOf(Customer c, bool inYourStorage)
        {
            if (c == null || Customer.Blank(c.AgentLocation)) return null;
            if (c.AgentLocation.StartsWith("\\\\", StringComparison.Ordinal)) return PlaceShare;
            if (ReceiverStore.IsReceiver(c.AgentLocation)) return PlaceServer;
            return inYourStorage ? PlaceOwn : PlaceAzure;
        }

        // Whether old uploads are deleted, from the listing: an upload older than the days (and a day or so for the rule
        // to run) says nothing deletes them. days is the setting of Hosted storage, the choice of a customer with storage
        // in its own Azure (Retention.SessionDays), or 30 elsewhere.
        public static CheckLine RetentionLine(string place, List<StoreEntry> sessions, int days, DateTime nowUtc)
        {
            return RetentionLine(place, sessions, days, nowUtc, null);
        }

        // old: what Check my setup counted on a file share that is older than the days kept (ShareCleanUp.Count, which
        // reads only), or null. A share has no rule that deletes old uploads, so the line offers Delete old uploads,
        // which asks first.
        public const string DoDeleteOld = "deleteold";
        public const string ShareCleanNote = " A file share has no rule of its own: when uploads are older, Check my setup counts them and offers Delete old uploads.";

        public static CheckLine RetentionLine(string place, List<StoreEntry> sessions, int days, DateTime nowUtc, ShareOldCount old)
        {
            if (place == PlaceShare && old != null && sessions != null)
            {
                if (days <= 0) days = StorageSecurity.DefaultDays;
                if (old.Uploads > 0)
                    return CheckLine.Make(Retention, CheckLevel.Warn, "Old uploads are kept", old.Text() + " They hold device names, users and logs. A file share has no rule of its own that deletes them: Delete old uploads deletes them from this PC, after you confirm.", ShareCleanUp.Button + "\u2026", DoDeleteOld);
                if (old.Problem != null)
                    return CheckLine.Make(Retention, CheckLevel.Unknown, "Old uploads", "The folders sessions and logs on the share could not be read to count what is older than " + days + " days: " + Plain(old.Problem) + ".", "", "");
                int n0 = 0;
                foreach (StoreEntry e in Sessions(sessions)) if (e.ModifiedUtc > DateTime.MinValue) n0++;
                if (n0 == 0) return CheckLine.Make(Retention, CheckLevel.Good, "Old uploads", "Nothing is there yet. Uploads are kept " + days + " days." + ShareCleanNote, "", "");
                return CheckLine.Make(Retention, CheckLevel.Good, "No old uploads", "No upload on the share is older than " + days + " days." + ShareCleanNote, "", "");
            }

            if (place == null || sessions == null) return null;
            DateTime oldest = DateTime.MaxValue;
            int n = 0;
            foreach (StoreEntry e in Sessions(sessions))
                if (e.ModifiedUtc > DateTime.MinValue) { n++; if (e.ModifiedUtc < oldest) oldest = e.ModifiedUtc; }
            if (days <= 0) days = StorageSecurity.DefaultDays;
            if (n == 0) return CheckLine.Make(Retention, CheckLevel.Good, "Old uploads", "Nothing is there yet. Uploads should be deleted " + days + " days after they last changed.", "", "");
            int age = (int)Math.Floor((nowUtc - oldest).TotalDays);
            if (age <= days + RetentionSlackDays)
                return CheckLine.Make(Retention, CheckLevel.Good, "Old uploads are deleted", "The oldest upload is " + Math.Max(0, age) + (age == 1 ? " day" : " days") + " old; uploads are kept " + days + " days.", "", "");
            string what = "The oldest upload is " + age + " days old, so nothing deletes uploads after " + days + " days. They hold device names, users and logs. ";
            if (place == PlaceOwn)
                return CheckLine.Make(Retention, CheckLevel.Warn, "Old uploads are kept", what + "Add the lifecycle rule " + StorageSecurity.RuleName + " in Check security.", "Check security", DoSecurity);
            if (place == PlaceAzure)
                return CheckLine.Make(Retention, CheckLevel.Warn, "Old uploads are kept", what + "Check the lifecycle rule trackvice-cleanup in the customer's storage account (Lifecycle management in the Azure portal), or let Keep data set it.", "Keep data", DoKeepData);
            if (place == PlaceShare)
                return CheckLine.Make(Retention, CheckLevel.Warn, "Old uploads are kept", what + "On the file server, delete files older than " + days + " days in sessions and logs once a day, for example with a scheduled task.", "", "");
            return CheckLine.Make(Retention, CheckLevel.Warn, "Old uploads are kept", what + "On the web server, run find <root>/<folder> -type f -mtime +" + days + " -delete once a day from cron (docs/WITHOUT-AZURE.md).", "", "");
        }

        // The settings of Hosted storage that keep the uploads private: anonymous access off, HTTPS only, TLS 1.2 or later,
        // and the lifecycle rule. sc is what Azure said, or null with the error; signedIn false when there is no Azure
        // sign-in to read it with.
        public static CheckLine StorageSettingsLine(SecurityCheck sc, int days, Exception error, bool signedIn)
        {
            if (!signedIn)
                return CheckLine.Make(StorageSettings, CheckLevel.Unknown, "Settings of Hosted storage", "Sign in to Azure to read whether the storage allows public access, plain HTTP or old TLS. Reading changes nothing.", "Sign in", DoSignIn);
            if (error != null || sc == null)
                return CheckLine.Make(StorageSettings, CheckLevel.Unknown, "Settings of Hosted storage", "Could not be read" + (error != null ? ": " + Plain(error.Message) : "."), "Check security", DoSecurity);
            if (days <= 0) days = StorageSecurity.DefaultDays;
            List<SecurityItem> items = sc.Items(days);
            bool pub = Ok(items, StorageSecurity.PublicAccessId), https = Ok(items, StorageSecurity.HttpsId), tls = Ok(items, StorageSecurity.TlsId), rule = Ok(items, StorageSecurity.RuleId);
            string text = "Storage allows public access: " + (pub ? "no" : "yes") + ". HTTPS only: " + (https ? "yes" : "no") + ". TLS 1.2 minimum: " + (tls ? "yes" : "no")
                + ". Uploads deleted after " + days + " days: " + (rule ? "yes" : "no") + ".";
            if (!pub || !https || !tls)
                return CheckLine.Make(StorageSettings, CheckLevel.Bad, "Hosted storage is not locked down", text + " Check security changes each setting after you confirm it.", "Check security", DoSecurity);
            if (!rule)
                return CheckLine.Make(StorageSettings, CheckLevel.Warn, "Hosted storage keeps uploads", text + " Check security adds the lifecycle rule.", "Check security", DoSecurity);
            return CheckLine.Make(StorageSettings, CheckLevel.Good, "Hosted storage is locked down", text, "", "");
        }

        static bool Ok(List<SecurityItem> items, string id)
        {
            foreach (SecurityItem i in items) if (i.Id == id) return i.Ok;
            return false;
        }

        // The version published for the devices, against this TrackVice.
        public static CheckLine PublishedLine(string published, string running, Exception error)
        {
            if (error != null) return VersionLine(null, running, error);
            PlaceLook p = new PlaceLook();
            p.Running = running ?? "";
            p.Version = SemVer.IsValid(published) ? published : "";
            if (string.IsNullOrEmpty(published)) p.Found = PlaceFound.Nothing;
            else if (p.Version.Length == 0 || !SemVer.IsValid(running)) p.Found = PlaceFound.Same;
            else
            {
                int c = SemVer.Compare(p.Version, running);
                p.Found = c < 0 ? PlaceFound.Older : c > 0 ? PlaceFound.Newer : PlaceFound.Same;
            }
            if (p.Version.Length == 0 && p.Found == PlaceFound.Same) p.Version = published;
            return VersionLine(p, running, null);
        }

        // "The devices get TrackVice X; this PC runs Y", from what AgentPlace.Look found where this customer's agents read
        // their updates. Publish puts this version there when it is behind, or (after a question) signed with another key.
        public static CheckLine VersionLine(PlaceLook p, string running, Exception error)
        {
            if (error != null || p == null)
                return CheckLine.Make(Published, CheckLevel.Unknown, "The version for the devices", error == null ? "Not checked." : "Could not be read: " + Plain(error.Message), "", "");
            string pc = string.IsNullOrEmpty(running) ? "" : "; this PC runs " + running;
            string title = "The devices get TrackVice " + p.Version + pc;
            switch (p.Found)
            {
                case PlaceFound.Nothing:
                    return SafeLine(Published, CheckLevel.Bad, "No version is there for the devices", "The agent cannot be installed until TrackVice is where its agents read updates. Update the agents puts " + running + " there.", "Update\u2026", DoPublish);
                case PlaceFound.Older:
                    return SafeLine(Published, CheckLevel.Warn, title, "New devices install " + p.Version + ". Update the agents puts " + running + " there, signed by this PC; installed agents update within 6 hours of their next start.", "Update\u2026", DoPublish);
                case PlaceFound.NoExe:
                    return SafeLine(Published, CheckLevel.Bad, "The devices get TrackVice " + p.Version + ", but its exe is missing", "New devices cannot install the agent. Update the agents puts " + running + " there again.", "Update\u2026", DoPublish);
                case PlaceFound.OtherKey:
                    if (p.Hosted)
                        return CheckLine.Make(Published, CheckLevel.Warn, (p.Version.Length > 0 ? title : "The devices get a version") + ", signed with another update signature", AgentPlace.OtherKeyText(p.Where, p.Version) + " Hosted storage holds the agents of every customer, so TrackVice does not replace it: run Update the agents on the PC that has that signature.", "", "");
                    return CheckLine.Make(Published, CheckLevel.Warn, (p.Version.Length > 0 ? title : "The devices get a version") + ", signed with another update signature", AgentPlace.OtherKeyText(p.Where, p.Version) + (p.OtherIsNewer ? " It is newer than this PC's, so putting this PC's version there would be a downgrade." : "") + " Update the agents asks before it replaces it.", "Update\u2026", DoPublish);
                case PlaceFound.Damaged:
                    return SafeLine(Published, CheckLevel.Bad, UpdateManifest.Name + " for the devices is damaged", "No device can install or update from it. Update the agents puts " + running + " there, signed by this PC.", "Update\u2026", DoPublish);
                case PlaceFound.Newer:
                    return CheckLine.Make(Published, CheckLevel.Good, title, "A newer version than this PC's. It is kept: TrackVice never puts an older one there.", "", "");
                default:
                    return CheckLine.Make(Published, CheckLevel.Good, title, "Devices install it and update to it.", "", "");
            }
        }

        // The versions the recent devices report, against the published one.
        public static CheckLine AgentsLine(List<StoreEntry> sessions, string published, DateTime nowUtc)
        {
            if (sessions == null)
                return CheckLine.Make(Agents, CheckLevel.Unknown, "Agent versions on the devices", "Not checked: the uploads could not be read.", "", "");
            int recent = 0, older = 0;
            foreach (StoreEntry e in Recent(sessions, nowUtc))
            {
                recent++;
                string v = Meta(e, "version");
                if (v != null && SemVer.IsValid(published) && SemVer.IsValid(v) && AgentVersions.Older(v, published)) older++;
            }
            if (recent == 0)
                return CheckLine.Make(Agents, CheckLevel.Unknown, "Agent versions on the devices", "No device has sent anything in the last " + QuietDays + " days.", "", "");
            // Without a published version there is nothing to compare with: the line does not say they run it.
            if (!SemVer.IsValid(published))
                return CheckLine.Make(Agents, CheckLevel.Unknown, "Agent versions on the devices", recent + (recent == 1 ? " device" : " devices") + " in the last " + QuietDays + " days. Their versions were not compared: the version for the devices is not known.", "", "");
            if (older > 0)
                return CheckLine.Make(Agents, CheckLevel.Warn, older + " of " + recent + " devices run an older agent", "They update to " + published + " by themselves within 6 hours of their next start. A device that stays off keeps the old one.", "Open the device list", DoList);
            return CheckLine.Make(Agents, CheckLevel.Good, "The devices run the version that is there for them", recent + (recent == 1 ? " device" : " devices") + " in the last " + QuietDays + " days.", "", "");
        }

        // The device heard from last.
        public static CheckLine LastLine(List<StoreEntry> sessions, DateTime nowUtc)
        {
            if (sessions == null)
                return CheckLine.Make(LastDevice, CheckLevel.Unknown, "The last device", "Not checked: the uploads could not be read.", "", "");
            StoreEntry last = null;
            foreach (StoreEntry e in Sessions(sessions))
                if (last == null || Updated(e) > Updated(last)) last = e;
            if (last == null)
                return CheckLine.Make(LastDevice, CheckLevel.Warn, "No device yet", "Enroll or reset one device to test the setup.", "How to test", DoTest);
            DateTime t = Updated(last);
            string who = Meta(last, "computer") ?? "A device";
            string ago = Ago(nowUtc - t);
            if ((nowUtc - t).TotalDays > QuietDays)
                return CheckLine.Make(LastDevice, CheckLevel.Warn, "Last device " + ago, who + ", on " + t.ToString("d MMMM yyyy", CultureInfo.InvariantCulture) + ". If devices were set up since, check the script in Intune.", "Open the device list", DoList);
            return CheckLine.Make(LastDevice, CheckLevel.Good, "Last device " + ago, who + ".", "Open the device list", DoList);
        }

        // The platform script in Intune: there, run as System, and assigned to devices. check is the result of
        // ScriptCheckApi.Check, or null with the error; signedIn false when there is no Intune sign-in yet.
        public static CheckLine ScriptLine(bool signedIn, ScriptCheck check, Exception error)
        {
            return ScriptLine(signedIn, check, error, false);
        }

        // canAdd: Add Intune can work for this customer (it has a customer code or a share on this PC). It assigns the
        // script that is there to a device group and keeps the assignments it has.
        public static CheckLine ScriptLine(bool signedIn, ScriptCheck check, Exception error, bool canAdd)
        {
            if (!signedIn)
                return CheckLine.Make(Script, CheckLevel.Unknown, "The script in Intune", "Sign in to the customer's Intune to check it. Signing in changes nothing.", "Sign in", DoSignIn);
            if (error != null)
            {
                bool missing = error.Message.IndexOf("has no platform script", StringComparison.OrdinalIgnoreCase) >= 0;
                return missing
                    ? CheckLine.Make(Script, CheckLevel.Bad, "The script is not in Intune", "New devices do not get the agent. Set up a customer adds it, and finds what is there.", "Set up a customer", DoWizard)
                    : CheckLine.Make(Script, CheckLevel.Unknown, "The script in Intune", "Could not be checked: " + Plain(error.Message), "", "");
            }
            if (check == null) return CheckLine.Make(Script, CheckLevel.Unknown, "The script in Intune", "Not checked.", "", "");
            string text = check.Text;
            if (check.UsersTargeted)
            {
                // Without a device assignment to keep, the assignments are changed in Intune: the customer code cannot do it.
                if (!check.CanFix) return CheckLine.Make(Script, CheckLevel.Bad, "The script also runs for users", text, "Open in Intune", ScriptOverlaps.DoOpenScripts);
                if (check.Unsure) text += "\nTrackVice found this script by its name only: nothing in it says it is TrackVice's. Change its assignments only if it is the one Set up a customer added.";
                CheckLine u = CheckLine.Make(Script, CheckLevel.Bad, "The script also runs for users", text, check.FixButton, DoFixScript);
                // A script found by its name only may be someone else's: changing it is a choice, not for Fix all.
                u.Safe = !check.Unsure;
                return u;
            }
            if (check.NotAssigned || text.IndexOf("Assigned to: nothing", StringComparison.Ordinal) >= 0)
                return CheckLine.Make(Script, CheckLevel.Bad, "The script is not assigned to any group", text, canAdd ? "Add Intune" : "Set up a customer", canAdd ? DoAddIntune : DoWizard);
            if (check.RunsAsUser || text.IndexOf("Update the script in Intune", StringComparison.Ordinal) >= 0)
                return CheckLine.Make(Script, CheckLevel.Warn, "The script has a setting to change", text, "Open the customer code", DoCustomerCode);
            return CheckLine.Make(Script, CheckLevel.Good, "The script is in Intune and assigned", text, "", "");
        }

        public const string ScriptNameId = "scriptname", DoRenameScript = "renamescript";

        // The customer's script still has the name or description from before 2.8.1 ("TrackVice agent"), so two customers
        // in one tenant cannot be told apart. Null when it has the name of this customer. Rename changes the name and
        // description only.
        public static CheckLine ScriptNameLine(FoundScript f, string customer)
        {
            return ScriptNameLine(f, customer, null);
        }

        // title: the name chosen for the script in Set up a customer (CustomerNames.ScriptTitleOf). That name is not old.
        public static CheckLine ScriptNameLine(FoundScript f, string customer, string title)
        {
            string to = string.IsNullOrEmpty(title) ? ScriptNames.Name(customer) : title.Trim();
            if (f == null || !ScriptNames.Outdated(f, customer, to)) return null;
            string detail = "In Intune it is called " + f.Name + (string.Equals(f.Name, to, StringComparison.Ordinal) ? ", with the description from before 2.8.1" : "") + ". Rename gives it the name " + to + " and a description that names " + customer + " and its storage. Its content and assignments stay as they are.";
            if (f.Unsure) detail += " TrackVice found it by its old name only: rename it only if it is " + customer + "'s.";
            CheckLine l = CheckLine.Make(ScriptNameId, CheckLevel.Warn, "The script has the old name", detail, "Rename", DoRenameScript);
            // Found by its old name only, it may be another customer's: that is a choice, not for Fix all.
            l.Safe = !f.Unsure;
            return l;
        }

        public static string RenameQuestion(FoundScript f, string customer)
        {
            return RenameQuestion(f, customer, null);
        }

        public static string RenameQuestion(FoundScript f, string customer, string title)
        {
            return "Rename the platform script " + f.Name + " to " + (string.IsNullOrEmpty(title) ? ScriptNames.Name(customer) : title.Trim()) + " and give it a description for " + customer + "?\n\nOnly the name and description change. Its content and assignments stay as they are."
                + (f.Unsure ? "\n\nTrackVice found it by its old name only. Choose Yes only if it holds " + customer + "'s customer code." : "");
        }

        public const string WayIntune = "way-intune", WayTs = "way-ts", DoAddIntune = "addintune", DoAddTs = "addts";

        // One line per way the devices can get the agent, from what this PC recorded: the one that is there, and the
        // one to add with its button. Nothing set up at all needs a look; one way that is there is enough.
        public static List<CheckLine> WayLines(CustomerWay rec)
        {
            return WayLines(rec, true, "");
        }

        // canAdd: the customer has a file share or a customer code on this PC, which Add Intune and Add a task sequence
        // need. Without it the lines send the person to Set up a customer, and no button is shown that cannot work.
        // The record is this PC's own, so a line never says that no device gets the agent: another PC may have set it up.
        public static List<CheckLine> WayLines(CustomerWay rec, bool canAdd, string customer)
        {
            List<CheckLine> l = new List<CheckLine>();
            bool intune = CustomerWays.HasIntune(rec), ts = CustomerWays.HasTs(rec);
            List<string> words = CustomerWays.Lines(rec, null, null);
            CheckLevel missing = intune || ts ? CheckLevel.Unknown : CheckLevel.Warn;
            string noCode = (string.IsNullOrEmpty(customer) ? "This customer" : customer) + " has no customer code on this PC, so TrackVice cannot add it from here. Set up a customer makes the code and the script.";
            string lead = intune || ts ? "Not used for now. " : "Not set up from this PC. ";
            if (intune) l.Add(CheckLine.Make(WayIntune, CheckLevel.Good, words[0], "Set up from this PC.", "", ""));
            else if (!canAdd) l.Add(CheckLine.Make(WayIntune, missing, "Intune: not set up from this PC", noCode, "Set up a customer", DoWizard));
            else l.Add(CheckLine.Make(WayIntune, missing, "Intune: not set up from this PC", lead + "Add Intune adds the platform script for Autopilot devices.", "Add Intune", DoAddIntune));
            if (ts) l.Add(CheckLine.Make(WayTs, CheckLevel.Good, words[words.Count - 1], "Set up from this PC.", "", ""));
            else if (!canAdd) l.Add(CheckLine.Make(WayTs, missing, "Task sequence: not set up from this PC", noCode, "", ""));
            else l.Add(CheckLine.Make(WayTs, missing, "Task sequence: not set up from this PC", lead + "Add a task sequence adds two steps that start the agent.", "Add a task sequence", DoAddTs));
            return l;
        }

        // ---------- helpers ----------

        static CheckLine SafeLine(string id, CheckLevel level, string title, string detail, string action, string actionId)
        {
            CheckLine l = CheckLine.Make(id, level, title, detail, action, actionId);
            l.Safe = true;
            return l;
        }

        static IEnumerable<StoreEntry> Sessions(List<StoreEntry> all)
        {
            foreach (StoreEntry e in all)
                if (e != null && !string.IsNullOrEmpty(e.Name) && !e.Name.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) yield return e;
        }

        static int Count(List<StoreEntry> all)
        {
            int n = 0;
            if (all != null) foreach (StoreEntry e in Sessions(all)) n++;
            return n;
        }

        static List<StoreEntry> Recent(List<StoreEntry> all, DateTime nowUtc)
        {
            List<StoreEntry> l = new List<StoreEntry>();
            foreach (StoreEntry e in Sessions(all)) if ((nowUtc - Updated(e)).TotalDays <= QuietDays) l.Add(e);
            return l;
        }

        static DateTime Updated(StoreEntry e)
        {
            DateTime? t = Time(Meta(e, "updated"));
            // A device clock ahead, or a time made up, does not make a device the last one for ever: the store's time caps it.
            // A device clock behind does not make a device that just sent look quiet: the store's time is when it was heard.
            DateTime u = t ?? e.ModifiedUtc;
            if (e.ModifiedUtc > DateTime.MinValue && (u > e.ModifiedUtc.AddHours(1) || u < e.ModifiedUtc)) return e.ModifiedUtc;
            return u;
        }

        static string Meta(StoreEntry e, string key)
        {
            string v;
            // Metadata is written by the devices: shown only cleaned and cut, as in the device list.
            if (!e.Meta.TryGetValue(key, out v)) return null;
            v = Txt.Clean(v, Session.MaxName, false);
            return string.IsNullOrEmpty(v) ? null : v;
        }

        static DateTime? Time(string s)
        {
            DateTime t;
            if (string.IsNullOrEmpty(s)) return null;
            return DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t) ? t : (DateTime?)null;
        }

        static string Query(string link, string key)
        {
            int q = (link ?? "").IndexOf('?');
            if (q < 0) return null;
            foreach (string p in link.Substring(q + 1).Split('&'))
                if (p.StartsWith(key + "=", StringComparison.Ordinal)) return Uri.UnescapeDataString(p.Substring(key.Length + 1));
            return null;
        }

        static string PolicyOf(string link)
        {
            return Query(link, "si");
        }

        static string Ago(TimeSpan t)
        {
            if (t.TotalMinutes < 2) return "just now";
            if (t.TotalHours < 2) return ((int)t.TotalMinutes) + " minutes ago";
            if (t.TotalDays < 2) return ((int)t.TotalHours) + " hours ago";
            return ((int)t.TotalDays) + " days ago";
        }

        // A message for a line: no link or token from it is shown.
        public static string Plain(string message)
        {
            string m = ShareMask.Text(Txt.Clean(message, 1000, false) ?? "").Trim();
            int i = m.IndexOf("https://", StringComparison.OrdinalIgnoreCase);
            while (i >= 0)
            {
                int end = m.IndexOfAny(new char[] { ' ', '"', '\'', ')' }, i);
                string url = end < 0 ? m.Substring(i) : m.Substring(i, end - i);
                int q = url.IndexOf('?');
                string shortUrl = q < 0 ? url : url.Substring(0, q);
                m = m.Substring(0, i) + shortUrl + (end < 0 ? "" : m.Substring(end));
                i = m.IndexOf("https://", i + shortUrl.Length, StringComparison.OrdinalIgnoreCase);
            }
            if (m.Length > 0 && ".!?".IndexOf(m[m.Length - 1]) < 0) m += ".";
            return m;
        }
    }

    // The lines of Check my setup for TrackVice Live, only for a customer with live view on. Each reads only.
    public static class LiveViewCheck
    {
        public const string Page = "livepage", Settings = "livesettings", Storage = "livestorage", Cleanup = "livecleanup", Firewall = "livefirewall", Coverage = "livecoverage";
        public const string DoLiveView = "liveview", DoPage = "livepage", DoUpload = "liveupload";

        // The page in storage against the one built into this TrackVice. actual: the SHA-256 of the page as read, null when
        // it could not be read; there: false when there is none.
        // What a refusal by Azure means for a link TrackVice made, or null when the error is not one. Azure answers
        // 403 AuthenticationFailed both when a link has ended and when its access policy was removed or replaced.
        public static string Refused(Exception error, string link)
        {
            SetupException se = error as SetupException;
            if (se == null || se.Status != 403) return null;
            switch (se.Code)
            {
                case "AuthenticationFailed":
                    return "Azure refused " + link + " (AuthenticationFailed): the link has ended, or its access policy was removed or replaced, as Stop and Turn off do.";
                case "AuthorizationFailure":
                    return "Azure refused " + link + " (AuthorizationFailure): the storage firewall does not let this network in.";
                case "AuthorizationPermissionMismatch":
                    return "Azure refused " + link + " (AuthorizationPermissionMismatch): its access policy does not allow reading.";
            }
            return null;
        }

        public static CheckLine PageLine(bool there, string actual, string metaSha, string metaVersion, string embeddedSha, string embeddedVersion, Exception error)
        {
            string refused = Refused(error, "the page link");
            if (refused != null && ((SetupException)error).Code == "AuthorizationFailure")
                return CheckLine.Make(Page, CheckLevel.Bad, "Live view page", refused + " Viewers on this network see an error too. Allow their networks in the storage firewall.", "Live view…", DoLiveView);
            if (refused != null)
                return CheckLine.Make(Page, CheckLevel.Bad, "Live view page", refused + " Links show nothing until Replace publishes the page with a new page link; device and customer links made before keep working.", "Replace", DoPage);
            if (error != null) return CheckLine.Make(Page, CheckLevel.Unknown, "Live view page", "The page could not be read: " + SetupCheck.Plain(error.Message), "Live view…", DoLiveView);
            if (!there) return CheckLine.Make(Page, CheckLevel.Bad, "Live view page", "There is no live view page in the customer's storage, so links show nothing. Replace publishes the one of this TrackVice.", "Replace", DoPage);
            if (actual == embeddedSha) return CheckLine.Make(Page, CheckLevel.Good, "Live view page", "The page " + (metaVersion ?? embeddedVersion) + " is the one built into this TrackVice.", null, null);
            string says = Txt.Short(Txt.Clean(metaVersion ?? "", 40, false) ?? "", 20);
            bool newer = LiveViewPage.CompareVersions(metaVersion, embeddedVersion) > 0, whole = actual != null && metaSha != null && actual == metaSha.ToLowerInvariant();
            // A newer page is never replaced from here, and this version cannot know it: what the page says of itself is no proof.
            if (newer)
                return whole
                    ? CheckLine.Make(Page, CheckLevel.Warn, "Live view page", "The page says it is " + says + ", newer than this TrackVice, so it cannot be checked here. Update TrackVice on this PC and check again. " + LiveViewPage.OffAndOn, "Live view\u2026", DoLiveView)
                    : CheckLine.Make(Page, CheckLevel.Bad, "Live view page", "The live view page was changed outside TrackVice. It says it is " + says + ", newer than this TrackVice, so it is not replaced from here. " + LiveViewPage.OffAndOn, "Live view\u2026", DoLiveView);
            if (whole)
            {
                if (!LiveViewPage.IsReleased(metaVersion, actual))
                    return CheckLine.Make(Page, CheckLevel.Warn, "Live view page", "The page says it is " + (says.Length > 0 ? says : "of no version") + ", but it is not the page of that version. Replace it before you share links.", "Replace", DoPage);
                if (SemVer.IsValid(metaVersion) && SemVer.IsValid(embeddedVersion) && SemVer.Compare(metaVersion, embeddedVersion) < 0)
                    return CheckLine.Make(Page, CheckLevel.Warn, "Live view page", "A newer page is available: the page in storage is " + metaVersion + ", this TrackVice has " + embeddedVersion + ".", "Update the page", DoPage);
                return CheckLine.Make(Page, CheckLevel.Good, "Live view page", "The page " + metaVersion + " was put there by another TrackVice.", null, null);
            }
            return CheckLine.Make(Page, CheckLevel.Bad, "Live view page", "The live view page was changed outside TrackVice. Replace it before you share links.", "Replace", DoPage);
        }

        // agent/live.json: signed with this PC's update key, live on, upload link good for more than 60 days.
        public static CheckLine SettingsLine(byte[] file, Exception error, string publicKey, string agentRead, string sessionUpload, DateTime nowUtc)
        {
            string name = LiveViewSettings.Name;
            string refused = Refused(error, "the agents' read link");
            if (refused != null) return CheckLine.Make(Settings, CheckLevel.Bad, name, refused + " Agents cannot read " + name + " or their updates until the customer code's links work again.", "Open the customer code", SetupCheck.DoCustomerCode);
            if (error != null) return CheckLine.Make(Settings, CheckLevel.Unknown, name, name + " could not be read: " + SetupCheck.Plain(error.Message), null, null);
            if (file == null) return CheckLine.Make(Settings, CheckLevel.Bad, name, "There is no " + name + " where the agents read their updates, so no agent writes the live view. Turn on live view again.", "Live view…", DoLiveView);
            LiveViewSettings s;
            string why = LiveViewSettings.Refuse(file, publicKey, DateTime.MinValue, agentRead, sessionUpload, nowUtc, out s);
            if (why != null) return CheckLine.Make(Settings, CheckLevel.Bad, name, SetupCheck.Plain(why) + " Turn on live view again from this PC.", "Live view…", DoLiveView);
            if (!s.On) return CheckLine.Make(Settings, CheckLevel.Bad, name, name + " says live view is off, so agents do not write it. Turn on live view again.", "Live view…", DoLiveView);
            Dictionary<string, string> q = LiveViewLink.ParseQuery(new Uri(s.Upload).Query.TrimStart('?'));
            DateTime se;
            if (q != null && q.ContainsKey("se") && LiveViewLink.TryTime(q["se"], out se))
            {
                double days = (se - nowUtc).TotalDays;
                if (days < LiveViewContract.UploadWarnDays)
                    return CheckLine.Make(Settings, CheckLevel.Warn, name, "Signed by this PC, live view on. Its upload link ends on " + se.ToString("d MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture) + ", in " + Math.Max(0, (int)days) + " days: make a new one.", "Live view…", DoLiveView);
                return CheckLine.Make(Settings, CheckLevel.Good, name, "Signed by this PC, live view on, published " + s.PublishedUtc.ToLocalTime().ToString("d MMMM yyyy, HH:mm", System.Globalization.CultureInfo.InvariantCulture) + ". The agents' upload link works until " + se.ToString("d MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture) + ".", null, null);
            }
            return CheckLine.Make(Settings, CheckLevel.Good, name, "Signed by this PC, live view on.", null, null);
        }

        // Containers and policies: read with the account key, so only after a sign-in in the live view window.
        public static CheckLine StorageLine(LiveViewPolicies p)
        {
            string title = "Live view containers and access policies";
            if (p == null) return CheckLine.Make(Storage, CheckLevel.Unknown, title, "The containers, access policies and the cleanup rule are read with the account key: Check in Customers > Live view signs in and checks them.", "Live view…", DoLiveView);
            if (!p.LiveContainer || !p.WebContainer) return CheckLine.Make(Storage, CheckLevel.Bad, title, "The container " + (!p.LiveContainer ? LiveViewContract.LiveContainer : LiveViewContract.WebContainer) + " is missing. Turn on live view again.", "Live view…", DoLiveView);
            if (!p.Complete)
            {
                List<string> miss = new List<string>();
                if (p.Up == null) miss.Add(LiveViewContract.Up);
                if (p.Dev == null) miss.Add(LiveViewContract.Dev);
                if (p.CustA == null) miss.Add(LiveViewContract.CustA);
                if (p.CustB == null) miss.Add(LiveViewContract.CustB);
                if (p.Page == null) miss.Add(LiveViewContract.Page);
                return CheckLine.Make(Storage, CheckLevel.Bad, title, "Missing: " + string.Join(", ", miss.ToArray()) + ". Turn on live view again: what is there stays.", "Live view…", DoLiveView);
            }
            return CheckLine.Make(Storage, CheckLevel.Good, title, LiveViewContract.LiveContainer + " has " + p.Up + ", " + p.Dev + ", " + p.CustA + " and " + p.CustB + "; " + LiveViewContract.WebContainer + " has " + p.Page + ".", null, null);
        }

        public static CheckLine CleanupLine(bool? has)
        {
            string title = "Cleanup rule " + LiveViewContract.RuleName;
            if (!has.HasValue) return CheckLine.Make(Cleanup, CheckLevel.Unknown, title, "Checked with a sign-in to the customer's Azure in Customers > Live view.", null, null);
            if (!has.Value) return CheckLine.Make(Cleanup, CheckLevel.Bad, title, "The lifecycle rule that deletes summaries after 7 days is missing. Turn on live view again to add it.", "Live view…", DoLiveView);
            return CheckLine.Make(Cleanup, CheckLevel.Good, title, "Summaries are deleted 7 days after their last change.", null, null);
        }

        public static CheckLine FirewallLine(string text)
        {
            return text == null ? null : CheckLine.Make(Firewall, CheckLevel.Warn, "Storage firewall", text + " Viewers on other networks see an error.", null, null);
        }

        // Sessions of the last 7 days without a live view ID came from agents older than 2.8, which write no live view.
        public static CheckLine CoverageLine(List<StoreEntry> sessions, DateTime nowUtc)
        {
            int all = 0, old = 0;
            string title = "Agents that write the live view";
            if (sessions == null) return CheckLine.Make(Coverage, CheckLevel.Unknown, title, "Not checked: the uploads could not be read.", null, null);
            foreach (StoreEntry e in sessions)
            {
                // The .meta files next to the uploads are not devices.
                if (e == null || string.IsNullOrEmpty(e.Name) || e.Name.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) continue;
                if (nowUtc - e.ModifiedUtc > TimeSpan.FromDays(7)) continue;
                all++;
                string id;
                if (!e.Meta.TryGetValue(AgentData.LiveIdMeta, out id) || !LiveViewContract.Did.IsMatch(id ?? "")) old++;
            }
            if (all == 0) return CheckLine.Make(Coverage, CheckLevel.Unknown, title, "No device uploaded in the last 7 days.", null, null);
            if (old == 0) return CheckLine.Make(Coverage, CheckLevel.Good, title, "All " + all + (all == 1 ? " device" : " devices") + " of the last 7 days run an agent that writes the live view.", null, null);
            return CheckLine.Make(Coverage, CheckLevel.Warn, title, old + " of " + all + " devices run an agent older than 2.8. They update themselves once 2.8 is there for this customer's devices.", "Update the agents…", SetupCheck.DoPublish);
        }
    }
}
