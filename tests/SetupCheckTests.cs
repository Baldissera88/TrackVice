namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // Check my setup: each line from what was read, and the one action for it.
    public static class SetupCheckTests
    {
        static readonly DateTime Now = new DateTime(2026, 11, 28, 22, 0, 0, DateTimeKind.Utc);

        static StoreEntry E(string name, DateTime t, string version, string computer)
        {
            StoreEntry e = new StoreEntry();
            e.Name = name;
            e.ModifiedUtc = t;
            if (version != null) e.Meta["version"] = version;
            if (computer != null) e.Meta["computer"] = computer;
            return e;
        }

        public static void Run()
        {
            Customer c = new Customer();
            c.Name = "Contoso";
            c.AgentLocation = "https://contosotrackvice.blob.core.windows.net/tv-contoso?si=viewer&sig=x";
            List<StoreEntry> none = new List<StoreEntry>();
            List<StoreEntry> some = new List<StoreEntry>(new StoreEntry[]
            {
                E("sessions/a.json.gz", Now.AddHours(-3), "2.1.1", "CONTOSO-LT0417"),
                E("sessions/a.json.gz.meta", Now.AddHours(-1), null, null),
                E("sessions/b.json.gz", Now.AddDays(-2), "2.0.4", "CONTOSO-LT0399"),
                E("sessions/c.json.gz", Now.AddDays(-90), "1.9.0", "OLD"),
            });

            CheckLine l = SetupCheck.StorageLine(c, some, null);
            T.Check(l.Level == CheckLevel.Good && l.Detail.StartsWith("3 devices"), "storage: read, meta files not counted");
            l = SetupCheck.StorageLine(c, null, new SetupException("Could not reach contosotrackvice.blob.core.windows.net: https://contosotrackvice.blob.core.windows.net/tv-contoso?si=viewer&sig=SECRET failed"));
            T.Check(l.Level == CheckLevel.Bad && l.ActionId == SetupCheck.DoCustomerCode, "storage: not reachable is to fix");
            T.Check(l.Detail.IndexOf("sig=", StringComparison.Ordinal) < 0 && l.Detail.IndexOf("SECRET", StringComparison.Ordinal) < 0, "storage: no link secret in the line");
            Customer intune = new Customer();
            intune.Name = "Fabrikam";
            // 3.1.5: a customer that is read from Intune only is not a thing to look at; its line offers the agent.
            T.Eq(CheckLevel.Good, SetupCheck.StorageLine(intune, null, null).Level, "storage: Intune only is no problem");
            T.Check(SetupCheck.StorageLine(c, none, null).Detail.StartsWith("No device"), "storage: empty");
            Customer share = new Customer();
            share.Name = "Woodgrove";
            share.AgentLocation = @"\\fs01\TrackVice";
            T.Check(SetupCheck.StorageLine(share, none, null).Title.StartsWith("The file share"), "storage: a share is named a share");

            string upload = "https://contosotrackvice.blob.core.windows.net/tv-contoso?sv=2024-11-04&si=upload2&sr=c&sig=x";
            List<AccessPolicy> pol = new List<AccessPolicy>();
            AccessPolicy p = new AccessPolicy();
            p.Id = "upload2";
            p.Expiry = "2028-11-15T09:00:00Z";
            pol.Add(p);
            l = SetupCheck.LinksLine(upload, pol, true, Now);
            T.Check(l.Level == CheckLevel.Good && l.Detail.Contains("2028"), "links: good with the date");
            p.Expiry = Now.AddDays(20).ToString("o");
            l = SetupCheck.LinksLine(upload, pol, true, Now);
            T.Check(l.Level == CheckLevel.Warn && l.ActionId == SetupCheck.DoNewLinks && l.Detail.Contains("20 days"), "links: stopping soon, renew");
            p.Expiry = Now.AddDays(-1).ToString("o");
            T.Eq(CheckLevel.Bad, SetupCheck.LinksLine(upload, pol, true, Now).Level, "links: stopped");
            T.Eq(CheckLevel.Unknown, SetupCheck.LinksLine(upload, null, false, Now).Level, "links: policy not readable without the key");
            T.Eq(SetupCheck.DoSignIn, SetupCheck.LinksLine(upload, null, false, Now).ActionId, "links: then sign in");
            T.Eq(CheckLevel.Bad, SetupCheck.LinksLine("https://x.blob.core.windows.net/tv-a?sp=cw&se=2026-01-01T00%3A00%3A00Z&sig=x", null, true, Now).Level, "links: a link with its own end date");
            T.Eq(CheckLevel.Unknown, SetupCheck.LinksLine("", null, true, Now).Level, "links: no code");

            T.Eq(CheckLevel.Good, SetupCheck.PublishedLine("2.1.1", "2.1.1", null).Level, "published: same");
            l = SetupCheck.PublishedLine("2.0.4", "2.1.1", null);
            T.Check(l.Level == CheckLevel.Warn && l.ActionId == SetupCheck.DoPublish, "published: older, publish");
            T.Eq(CheckLevel.Bad, SetupCheck.PublishedLine(null, "2.1.1", null).Level, "published: nothing");
            T.Eq(CheckLevel.Unknown, SetupCheck.PublishedLine(null, "2.1.1", new Exception("x")).Level, "published: not readable");

            l = SetupCheck.AgentsLine(some, "2.1.1", Now);
            T.Check(l.Level == CheckLevel.Warn && l.Title.StartsWith("1 of 2"), "agents: the older recent ones only");
            T.Eq(CheckLevel.Good, SetupCheck.AgentsLine(some, "2.0.4", Now).Level, "agents: all on the published one");
            T.Eq(CheckLevel.Unknown, SetupCheck.AgentsLine(none, "2.1.1", Now).Level, "agents: no recent device");

            l = SetupCheck.LastLine(some, Now);
            T.Check(l.Level == CheckLevel.Good && l.Title == "Last device 3 hours ago" && l.Detail.StartsWith("CONTOSO-LT0417"), "last: the newest, by name");
            T.Eq(CheckLevel.Warn, SetupCheck.LastLine(new List<StoreEntry>(new StoreEntry[] { some[3] }), Now).Level, "last: quiet for long");
            T.Eq(SetupCheck.DoTest, SetupCheck.LastLine(none, Now).ActionId, "last: none, how to test");

            T.Eq(SetupCheck.DoSignIn, SetupCheck.ScriptLine(false, null, null).ActionId, "script: sign in first");
            T.Eq(CheckLevel.Bad, SetupCheck.ScriptLine(true, null, new SetupException("This tenant has no platform script called TrackVice agent. Add customer adds it.")).Level, "script: missing");
            ScriptCheck sc = new ScriptCheck();
            sc.Lines.Add("Runs as: System.");
            sc.Lines.Add("Assigned to: TrackVice - Autopilot devices (devices only).");
            sc.Lines.Add("Excluded: Kiosk devices.");
            l = SetupCheck.ScriptLine(true, sc, null);
            T.Check(l.Level == CheckLevel.Good && l.Detail.Contains("Excluded: Kiosk devices"), "script: good, exclusions shown");
            sc.UserTargets.Add(new ScriptAssignment());
            sc.KeepNames.Add("TrackVice - Autopilot devices");
            l = SetupCheck.ScriptLine(true, sc, null);
            T.Check(l.Level == CheckLevel.Bad && l.ActionId == SetupCheck.DoFixScript, "script: users targeted, fix keeps the device groups");
            ScriptCheck nothing = new ScriptCheck();
            nothing.Lines.Add("Assigned to: nothing. Devices do not get the script.");
            T.Eq(CheckLevel.Bad, SetupCheck.ScriptLine(true, nothing, null).Level, "script: not assigned");

            List<CheckLine> lines = new List<CheckLine>();
            lines.Add(SetupCheck.PublishedLine("2.1.1", "2.1.1", null));
            T.Eq(CheckLevel.Good, SetupCheck.Overall(lines), "overall good");
            T.Eq("Contoso is set up well.", SetupCheck.Headline(lines, "Contoso"), "headline good");
            lines.Add(SetupCheck.PublishedLine("2.0.4", "2.1.1", null));
            T.Eq(CheckLevel.Warn, SetupCheck.Overall(lines), "overall soon");
            lines.Add(SetupCheck.PublishedLine(null, "2.1.1", null));
            T.Eq(CheckLevel.Bad, SetupCheck.Overall(lines), "overall fix");
            T.Eq("1 thing needs fixing, and 1 soon.", SetupCheck.Headline(lines, "Contoso"), "headline counts");
            T.Eq(CheckLevel.Unknown, SetupCheck.Overall(new List<CheckLine>()), "nothing checked");
            T.Eq("Not checked", SetupCheck.LevelText(CheckLevel.Unknown), "level text");
            T.Eq("Plain.", SetupCheck.Plain("Plain"), "plain adds a full stop");
        }
    }
}
