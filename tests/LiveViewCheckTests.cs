namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Security.Cryptography;

    // The live view lines of Check my setup.
    public static class LiveViewCheckTests
    {
        static readonly DateTime Now = new DateTime(2026, 12, 10, 8, 45, 0, DateTimeKind.Utc);

        public static void Run()
        {
            string a = new string('a', 64), b = new string('b', 64);
            // The page of 2.8.0 as it was released.
            const string Page280 = "38d2f945a5a2beb279d8733caff461999704c32282693faf045e814f35c0524e";
            T.Eq(CheckLevel.Good, LiveViewCheck.PageLine(true, a, a, "2.8.0", a, "2.8.0", null).Level, "check: the page of this TrackVice");
            CheckLine older = LiveViewCheck.PageLine(true, Page280, Page280, "2.8.0", a, "2.8.1", null);
            T.Check(older.Level == CheckLevel.Warn && older.Detail.StartsWith("A newer page is available") && older.Action == "Update the page", "check: an older 2.8.x page: Update the page");
            CheckLine changed = LiveViewCheck.PageLine(true, b, a, "2.8.0", a, "2.8.0", null);
            T.Check(changed.Level == CheckLevel.Bad && changed.Detail.StartsWith("The live view page was changed outside TrackVice") && changed.Action == "Replace", "check: a changed page: Replace");
            T.Eq(CheckLevel.Bad, LiveViewCheck.PageLine(false, null, null, null, a, "2.8.0", null).Level, "check: no page");
            // Azure's refusals, as the owner's account answered them.
            CheckLine gone = LiveViewCheck.PageLine(false, null, null, null, a, "2.8.0", new SetupException("x", 403, "AuthenticationFailed"));
            T.Check(gone.Level == CheckLevel.Bad && gone.Detail.Contains("AuthenticationFailed") && gone.Detail.Contains("removed or replaced") && gone.Action == "Replace", "check: a refused page link: Replace");
            CheckLine fw = LiveViewCheck.PageLine(false, null, null, null, a, "2.8.0", new SetupException("x", 403, "AuthorizationFailure"));
            T.Check(fw.Level == CheckLevel.Bad && fw.Detail.Contains("firewall"), "check: AuthorizationFailure is the firewall");
            T.Eq(CheckLevel.Unknown, LiveViewCheck.PageLine(false, null, null, null, a, "2.8.0", new SetupException("x", 500, "InternalError")).Level, "check: other errors stay unknown");
            CheckLine rd = LiveViewCheck.SettingsLine(null, new SetupException("x", 403, "AuthenticationFailed"), null, null, null, DateTime.UtcNow);
            T.Check(rd.Level == CheckLevel.Bad && rd.Detail.Contains("agents' read link") && rd.Detail.Contains("AuthenticationFailed"), "check: a refused read link of the agents");
            T.Check(LiveViewCheck.Refused(new Exception("x"), "l") == null, "check: not a refusal");
            T.Eq(CheckLevel.Unknown, LiveViewCheck.PageLine(false, null, null, null, a, "2.8.0", new SetupException("HTTP 403")).Level, "check: page not readable");

            using (RSACryptoServiceProvider key = UpdateKeys.Create())
            {
                string code = LiveViewDemo.Code(key);
                CustomerCode c = CustomerCode.Parse(code);
                LiveViewSettings s = new LiveViewSettings();
                s.Upload = LiveViewSas.Upload(DemoLiveWeb.Endpoint, DemoLiveWeb.Account, "live-up-1", Now.AddMinutes(-15), Now.AddYears(2), Now, DemoLiveWeb.Key);
                s.Salt = LiveViewFixtures.Salt;
                s.PublishedUtc = Now;
                s.Sign(key);
                CheckLine l = LiveViewCheck.SettingsLine(s.ToJson(), null, c.Key, c.Agent, c.Upload, Now);
                T.Check(l.Level == CheckLevel.Good && l.Detail.Contains("Signed by this PC, live view on"), "check: live.json good: " + l.Detail);
                T.Eq(CheckLevel.Warn, LiveViewCheck.SettingsLine(s.ToJson(), null, c.Key, c.Agent, c.Upload, Now.AddYears(2).AddDays(-30)).Level, "check: the upload link ends within 60 days");
                T.Eq(CheckLevel.Bad, LiveViewCheck.SettingsLine(null, null, c.Key, c.Agent, c.Upload, Now).Level, "check: no live.json");
                using (RSACryptoServiceProvider other = UpdateKeys.Create())
                    T.Eq(CheckLevel.Bad, LiveViewCheck.SettingsLine(s.ToJson(), null, UpdateKeys.PublicKey(other), c.Agent, c.Upload, Now).Level, "check: signed with another key");
                LiveViewSettings off = new LiveViewSettings();
                off.Live = "off"; off.Salt = LiveViewFixtures.Salt; off.PublishedUtc = Now; off.Sign(key);
                T.Eq(CheckLevel.Bad, LiveViewCheck.SettingsLine(off.ToJson(), null, c.Key, c.Agent, c.Upload, Now).Level, "check: live.json says off");
            }
            T.Eq(CheckLevel.Unknown, LiveViewCheck.StorageLine(null).Level, "check: storage needs a sign-in");
            LiveViewPolicies p = new LiveViewPolicies();
            p.Up = "live-up-1"; p.Dev = "live-dev-2"; p.CustA = "live-cust-a-1"; p.CustB = "live-cust-b-1"; p.Page = "page-1";
            CheckLine sl = LiveViewCheck.StorageLine(p);
            T.Check(sl.Level == CheckLevel.Good && sl.Detail.Contains("live-dev-2") && sl.Detail.Contains("page-1"), "check: storage names the policies");
            p.CustB = null;
            T.Check(LiveViewCheck.StorageLine(p).Level == CheckLevel.Bad && LiveViewCheck.StorageLine(p).Detail.Contains("live-cust-b"), "check: a missing policy");
            p.LiveContainer = false;
            T.Check(LiveViewCheck.StorageLine(p).Detail.Contains("trackvice-live is missing"), "check: a missing container");
            T.Eq(CheckLevel.Bad, LiveViewCheck.CleanupLine(false).Level, "check: no cleanup rule");
            T.Eq(CheckLevel.Good, LiveViewCheck.CleanupLine(true).Level, "check: cleanup rule");
            T.Check(LiveViewCheck.FirewallLine(null) == null && LiveViewCheck.FirewallLine("x").Level == CheckLevel.Warn, "check: firewall warns");
            List<StoreEntry> sessions = new List<StoreEntry>();
            for (int i = 0; i < 40; i++)
            {
                StoreEntry e = new StoreEntry();
                e.Name = "sessions/" + i + ".json.gz";
                e.ModifiedUtc = Now.AddDays(-(i % 10));
                if (i % 2 == 0) e.Meta[AgentData.LiveIdMeta] = LiveViewFixtures.Did;
                sessions.Add(e);
            }
            CheckLine cov = LiveViewCheck.CoverageLine(sessions, Now);
            T.Check(cov.Level == CheckLevel.Warn && cov.Detail.StartsWith("16 of 32 devices run an agent older than 2.8"), "check: coverage counts the last 7 days: " + cov.Detail);
            T.Eq(SetupCheck.DoPublish, cov.ActionId, "check: coverage offers Publish");
            sessions.RemoveAll(delegate (StoreEntry e) { return !e.Meta.ContainsKey(AgentData.LiveIdMeta); });
            T.Eq(CheckLevel.Good, LiveViewCheck.CoverageLine(sessions, Now).Level, "check: every agent writes it");
            T.Eq(CheckLevel.Unknown, LiveViewCheck.CoverageLine(new List<StoreEntry>(), Now).Level, "check: no devices");
        }
    }
}
