namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // Check my setup: how long the links work, whether old uploads are deleted, and the settings of Your storage.
    public static class HardeningTests
    {
        static readonly DateTime Now = new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);

        static StoreEntry E(string name, DateTime t)
        {
            StoreEntry e = new StoreEntry();
            e.Name = name;
            e.ModifiedUtc = t;
            return e;
        }

        static SecurityCheck Locked()
        {
            SecurityCheck s = new SecurityCheck();
            s.PublicAccess = false;
            s.HttpsOnly = true;
            s.Tls = "TLS1_2";
            s.RuleThere = true;
            s.RuleDays = 30;
            return s;
        }

        public static void Run()
        {
            PrivacyDoc();
            string upload = "https://contoso.blob.core.windows.net/tv-contoso?sv=2024-11-04&se=2028-12-01T10%3A00%3A00Z&sr=c&sp=cw&sig=x";
            CheckLine l = SetupCheck.LinksLine(upload, null, true, Now);
            T.Check(l.Level == CheckLevel.Good && l.Detail.IndexOf("730 more days", StringComparison.Ordinal) >= 0, "links: the days left are said");

            Customer c = new Customer();
            c.Name = "Contoso";
            T.Check(SetupCheck.PlaceOf(c, false) == null, "place: Intune only has none");
            c.AgentLocation = "https://contoso.blob.core.windows.net/tv-contoso?si=viewer&sig=x";
            T.Eq(SetupCheck.PlaceOwn, SetupCheck.PlaceOf(c, true), "place: Your storage");
            T.Eq(SetupCheck.PlaceAzure, SetupCheck.PlaceOf(c, false), "place: the customer's Azure");
            c.AgentLocation = @"\\fs01\TrackVice\Contoso";
            T.Eq(SetupCheck.PlaceShare, SetupCheck.PlaceOf(c, false), "place: a share");

            List<StoreEntry> fresh = new List<StoreEntry>(new StoreEntry[] { E("sessions/a.json.gz", Now.AddDays(-2)), E("sessions/b.json.gz", Now.AddDays(-20)) });
            List<StoreEntry> old = new List<StoreEntry>(fresh);
            old.Add(E("sessions/c.json.gz", Now.AddDays(-95)));
            old.Add(E("sessions/c.json.gz.meta", Now.AddDays(-400)));
            l = SetupCheck.RetentionLine(SetupCheck.PlaceOwn, fresh, 30, Now);
            T.Check(l.Level == CheckLevel.Good && l.Detail.StartsWith("The oldest upload is 20 days old", StringComparison.Ordinal), "retention: kept within the days");
            T.Eq(CheckLevel.Good, SetupCheck.RetentionLine(SetupCheck.PlaceOwn, new List<StoreEntry>(new StoreEntry[] { E("sessions/a.json.gz", Now.AddDays(-32)) }), 30, Now).Level, "retention: a day or two for the rule to run");
            l = SetupCheck.RetentionLine(SetupCheck.PlaceOwn, old, 30, Now);
            T.Check(l.Level == CheckLevel.Warn && l.ActionId == SetupCheck.DoSecurity && l.Detail.StartsWith("The oldest upload is 95 days old", StringComparison.Ordinal), "retention: old uploads in Your storage, with Check security; meta files do not count");
            T.Check(SetupCheck.RetentionLine(SetupCheck.PlaceServer, old, 30, Now).Detail.IndexOf("-mtime +30 -delete", StringComparison.Ordinal) >= 0, "retention: the cron line for your own web server");
            T.Check(SetupCheck.RetentionLine(SetupCheck.PlaceShare, old, 14, Now).Detail.IndexOf("older than 14 days", StringComparison.Ordinal) >= 0, "retention: a share, with the days");
            T.Check(SetupCheck.RetentionLine(SetupCheck.PlaceAzure, old, 30, Now).Detail.IndexOf("trackvice-cleanup", StringComparison.Ordinal) >= 0, "retention: the rule in the customer's Azure");
            T.Check(SetupCheck.RetentionLine(SetupCheck.PlaceOwn, null, 30, Now) == null, "retention: nothing listed, no line");
            T.Check(SetupCheck.RetentionLine(null, old, 30, Now) == null, "retention: no place, no line");
            T.Eq(CheckLevel.Good, SetupCheck.RetentionLine(SetupCheck.PlaceOwn, new List<StoreEntry>(), 0, Now).Level, "retention: nothing yet");

            l = SetupCheck.StorageSettingsLine(Locked(), 30, null, true);
            T.Check(l.Level == CheckLevel.Good && l.Detail == "Storage allows public access: no. HTTPS only: yes. TLS 1.2 minimum: yes. Uploads deleted after 30 days: yes.", "storage settings: locked down");
            SecurityCheck open = Locked();
            open.PublicAccess = null;
            l = SetupCheck.StorageSettingsLine(open, 30, null, true);
            T.Check(l.Level == CheckLevel.Bad && l.Detail.StartsWith("Storage allows public access: yes", StringComparison.Ordinal) && l.ActionId == SetupCheck.DoSecurity, "storage settings: public access not turned off is to fix");
            SecurityCheck tls = Locked();
            tls.Tls = "TLS1_0";
            T.Check(SetupCheck.StorageSettingsLine(tls, 30, null, true).Detail.IndexOf("TLS 1.2 minimum: no", StringComparison.Ordinal) >= 0, "storage settings: old TLS");
            SecurityCheck rule = Locked();
            rule.RuleDays = 90;
            T.Eq(CheckLevel.Warn, SetupCheck.StorageSettingsLine(rule, 30, null, true).Level, "storage settings: a rule with other days is to check");
            T.Check(SetupCheck.StorageSettingsLine(null, 30, null, false).ActionId == SetupCheck.DoSignIn, "storage settings: not signed in");
            l = SetupCheck.StorageSettingsLine(null, 30, new SetupException("Azure refused https://management.azure.com/x?sig=SECRET"), true);
            T.Check(l.Level == CheckLevel.Unknown && l.Detail.IndexOf("SECRET", StringComparison.Ordinal) < 0, "storage settings: an error, without the secret");
        }

        // docs/PRIVACY.md says how long each thing is kept: the numbers are those of the code.
        public static void PrivacyDoc()
        {
            string path = System.IO.Path.Combine("docs", "PRIVACY.md");
            T.Check(System.IO.File.Exists(path), "privacy doc: docs/PRIVACY.md is there");
            if (!System.IO.File.Exists(path)) return;
            string d = System.IO.File.ReadAllText(path);
            T.Check(d.Contains("The newest " + DeploymentHistory.MaxPerKey + " per profile"), "privacy doc: history per profile");
            T.Check(d.Contains("Up to " + RecentStore.MaxUnpinned + " that are not pinned") && d.Contains(RecentStore.MaxAgeDays + " days after it was last opened"), "privacy doc: recent devices");
            T.Check(d.Contains(DeviceLogs.KeepDays + " days after the download"), "privacy doc: log copies");
            T.Check(d.Contains(LocalData.DownloadLogDays + " days, at most 5,000 lines") && LocalData.DownloadLogLines == 5000, "privacy doc: downloads.log");
            T.Check(d.Contains(StorageSecurity.DefaultDays + " days after they last changed (Settings > Your storage > Check security, 7 to 90 days)") && StorageSecurity.DayChoices[0] == 7 && StorageSecurity.DayChoices[StorageSecurity.DayChoices.Length - 1] == 90, "privacy doc: storage retention");
            T.Check(d.Contains("at most 256 KB"), "privacy doc: agent.log size");
            T.Check(d.Contains("`" + Agent.TaskName + "`") || d.Contains("**" + Agent.TaskName + "**"), "privacy doc: the task name");
            T.Check(d.IndexOf("Claude", StringComparison.OrdinalIgnoreCase) < 0 && d.IndexOf(" AI ", StringComparison.Ordinal) < 0, "privacy doc: plain");
        }
    }
}
