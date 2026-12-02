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
    public static class SetupCheck
    {
        public const string Storage = "storage", Links = "links", Published = "published", Agents = "agents", LastDevice = "last", Script = "script", AgentLinks = "agentlinks";
        // Actions the window knows.
        public const string DoAgentLinks = "agentlinks", DoNewLinks = "newlinks", DoPublish = "publish", DoWizard = "wizard", DoFixScript = "fixscript", DoSignIn = "signin", DoList = "list", DoTest = "test", DoCustomerCode = "customercode";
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
            if (o == CheckLevel.Good) return customer + " is set up well.";
            if (o == CheckLevel.Unknown) return "Nothing could be checked yet.";
            if (fix > 0) return fix + (fix == 1 ? " thing needs" : " things need") + " fixing" + (soon > 0 ? ", and " + soon + " soon." : ".");
            return soon + (soon == 1 ? " thing needs" : " things need") + " a look soon.";
        }

        // Where the devices send their progress can be read: the uploads listed. sessions is what was listed, or null
        // with the error.
        public static CheckLine StorageLine(Customer c, List<StoreEntry> sessions, Exception error)
        {
            if (c == null || Customer.Blank(c.AgentLocation))
                return CheckLine.Make(Storage, CheckLevel.Unknown, "Where devices send their progress", "This customer has no agent destination: TrackVice reads it from Intune only.", "Set up a customer", DoWizard);
            string where = c.AgentLocation.StartsWith("\\\\", StringComparison.Ordinal) ? "The file share" : ReceiverStore.IsReceiver(c.AgentLocation) ? "Your own web server" : "Your storage";
            string gone = error != null && where == "Your storage" ? StorageReach.Explain(error.Message, new string[] { c.AgentLocation }, null) : null;
            if (gone != null)
                return CheckLine.Make(Storage, CheckLevel.Bad, "The storage account is gone", Plain(gone) + " Devices cannot send their progress. Set up the storage again in Set up a customer; then this customer needs a new customer code.", "Set up storage again", DoWizard);
            if (error != null)
                return CheckLine.Make(Storage, CheckLevel.Bad, where + " cannot be read", Plain(error.Message) + " Devices cannot be followed until this works.", "Open the customer code", DoCustomerCode);
            int n = Count(sessions);
            string shortName = where == "The file share" ? ShareStorage.ShortServer(c.AgentLocation) : null;
            if (shortName != null)
                return CheckLine.Make(Storage, CheckLevel.Warn, where + " can be read, by a short name", (n == 0 ? "No device has sent anything yet. " : n + (n == 1 ? " device has" : " devices have") + " sent their progress there. ") + ShareStorage.ShortServerWarning(shortName), "", "");
            return CheckLine.Make(Storage, CheckLevel.Good, where + " can be read", n == 0 ? "No device has sent anything yet." : n + (n == 1 ? " device has" : " devices have") + " sent their progress there.", "", "");
        }

        // When the links in the customer code stop working. policies are those of the customer's place in Your storage,
        // or null when they could not be read (then the link itself is looked at).
        public static CheckLine LinksLine(string uploadLink, List<AccessPolicy> policies, bool canRead, DateTime nowUtc)
        {
            if (string.IsNullOrEmpty(uploadLink))
                return CheckLine.Make(Links, CheckLevel.Unknown, "The customer code", "No customer code is kept on this PC for this customer.", "Set up a customer", DoWizard);
            if (ReceiverStore.IsReceiver(uploadLink))
                return CheckLine.Make(Links, CheckLevel.Good, "The customer code has no end date", "Its upload token works until it is changed in the configuration of your web server.", "", "");
            DateTime? end = null;
            if (policies != null)
            {
                string id = PolicyOf(uploadLink);
                foreach (AccessPolicy p in policies)
                    if (id != null && p.Id == id) end = Time(p.Expiry);
            }
            if (end == null) end = Time(Query(uploadLink, "se"));
            if (end == null)
                return CheckLine.Make(Links, CheckLevel.Unknown, "The customer code", canRead ? "TrackVice could not tell when the code stops working." : "Sign in to Azure to see when the code stops working: the account key of Your storage is not kept on this PC.", canRead ? "" : "Sign in", canRead ? "" : DoSignIn);
            string day = end.Value.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);
            double days = (end.Value - nowUtc).TotalDays;
            if (days <= 0)
                return CheckLine.Make(Links, CheckLevel.Bad, "The customer code has stopped working", "It stopped on " + day + ". Devices with it cannot send their progress. Make new links, then update the script in Intune.", "New links", DoNewLinks);
            if (days < LinkWarnDays)
                return CheckLine.Make(Links, CheckLevel.Warn, "The customer code stops soon", "It works until " + day + ", in " + Math.Max(1, (int)days) + " days. Make new links before then, and update the script in Intune.", "New links", DoNewLinks);
            return CheckLine.Make(Links, CheckLevel.Good, "The customer code works", "Until " + day + ".", "", "");
        }

        // The links of Your storage that every customer code holds to find updates and Collect diagnostics requests:
        // whether they can be stopped (New agent links), when they end, and whether this customer's script in Intune
        // still holds the ones from before the last New agent links. Null for a customer whose devices do not use them.
        public static CheckLine AgentLinksLine(OwnStorage own, string code, bool staleScript, DateTime nowUtc)
        {
            if (own == null || string.IsNullOrEmpty(code)) return null;
            string agent;
            try { agent = CustomerCode.Parse(code).Agent; }
            catch (Exception) { return null; }
            if (string.IsNullOrEmpty(agent) || agent.StartsWith("\\\\", StringComparison.Ordinal)) return null;
            if (staleScript)
                return CheckLine.Make(AgentLinks, CheckLevel.Bad, "The script in Intune has the old agent link",
                    "New agent links changed the customer code on this PC. Until the script in Intune has the new one, devices that get it find no updates and no Collect diagnostics requests.", "Open the customer code", DoCustomerCode);
            double days = (own.ExpiresUtc - nowUtc).TotalDays;
            string day = own.ExpiresUtc.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);
            if (own.ExpiresUtc > DateTime.MinValue && days <= 0)
                return CheckLine.Make(AgentLinks, CheckLevel.Bad, "The agent links have stopped working", "They stopped on " + day + ": devices find no updates. Make new agent links, then update the script in Intune.", "New agent links", DoAgentLinks);
            if (own.ExpiresUtc > DateTime.MinValue && days < LinkWarnDays)
                return CheckLine.Make(AgentLinks, CheckLevel.Warn, "The agent links stop soon", "They work until " + day + ". Make new agent links before then, and update each customer's script in Intune.", "New agent links", DoAgentLinks);
            if (!own.AgentLinksRevocable)
                return CheckLine.Make(AgentLinks, CheckLevel.Warn, "The agent links cannot be stopped", "Devices find updates and diagnostics requests through them. They were made without an access policy, so a copied one works until it expires. New agent links makes links you can stop; then update each customer's script in Intune.", "New agent links", DoAgentLinks);
            return CheckLine.Make(AgentLinks, CheckLevel.Good, "The agent links can be stopped", own.ExpiresUtc > DateTime.MinValue ? "Until " + day + "." : "", "", "");
        }

        // The version published for the devices, against this TrackVice.
        public static CheckLine PublishedLine(string published, string running, Exception error)
        {
            if (error != null)
                return CheckLine.Make(Published, CheckLevel.Unknown, "The version for the devices", "Could not be read: " + Plain(error.Message), "", "");
            if (string.IsNullOrEmpty(published))
                return CheckLine.Make(Published, CheckLevel.Bad, "No version is published for the devices", "The agent cannot be installed until TrackVice is published to Your storage.", "Publish", DoPublish);
            if (SemVer.IsValid(running) && SemVer.IsValid(published) && SemVer.Compare(published, running) < 0)
                return CheckLine.Make(Published, CheckLevel.Warn, "An older version is published", "Devices get TrackVice " + published + "; this PC has " + running + ". Publish, and agents update within 6 hours of their next start.", "Publish", DoPublish);
            return CheckLine.Make(Published, CheckLevel.Good, "TrackVice " + published + " is published", "Devices install it and update to it.", "", "");
        }

        // The versions the recent devices report, against the published one.
        public static CheckLine AgentsLine(List<StoreEntry> sessions, string published, DateTime nowUtc)
        {
            int recent = 0, older = 0;
            if (sessions != null)
                foreach (StoreEntry e in Recent(sessions, nowUtc))
                {
                    recent++;
                    string v = Meta(e, "version");
                    if (v != null && !string.IsNullOrEmpty(published) && AgentVersions.Older(v, published)) older++;
                }
            if (recent == 0)
                return CheckLine.Make(Agents, CheckLevel.Unknown, "Agent versions on the devices", "No device has sent anything in the last " + QuietDays + " days.", "", "");
            if (older > 0)
                return CheckLine.Make(Agents, CheckLevel.Warn, older + " of " + recent + " devices run an older agent", "They update to " + published + " by themselves within 6 hours of their next start. A device that stays off keeps the old one.", "Open the device list", DoList);
            return CheckLine.Make(Agents, CheckLevel.Good, "The devices run the published agent", recent + (recent == 1 ? " device" : " devices") + " in the last " + QuietDays + " days.", "", "");
        }

        // The device heard from last.
        public static CheckLine LastLine(List<StoreEntry> sessions, DateTime nowUtc)
        {
            StoreEntry last = null;
            if (sessions != null)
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
                return CheckLine.Make(Script, CheckLevel.Bad, "The script also runs for users", text, check.CanFix ? check.FixButton : "Open the customer code", check.CanFix ? DoFixScript : DoCustomerCode);
            if (text.IndexOf("Assigned to: nothing", StringComparison.Ordinal) >= 0)
                return CheckLine.Make(Script, CheckLevel.Bad, "The script is not assigned", text, "Set up a customer", DoWizard);
            if (check.RunsAsUser || text.IndexOf("Update the script in Intune", StringComparison.Ordinal) >= 0)
                return CheckLine.Make(Script, CheckLevel.Warn, "The script has a setting to change", text, "Open the customer code", DoCustomerCode);
            return CheckLine.Make(Script, CheckLevel.Good, "The script is in Intune and assigned", text, "", "");
        }

        // ---------- helpers ----------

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
            DateTime u = t ?? e.ModifiedUtc;
            return e.ModifiedUtc > DateTime.MinValue && u > e.ModifiedUtc.AddHours(1) ? e.ModifiedUtc : u;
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
}
