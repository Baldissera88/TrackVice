namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Security.Cryptography;
    using System.Text;

    // History records only where a rule deletes them (2.9.2): the signed agent/history.json and the agent's gate, the
    // rule added for older customers and at Azure's limit of 100 rules, the task sequence retry, the metadata size,
    // the cache of the records, Check my setup and the Hosted storage note.
    public static class HistoryFlagTests
    {
        static readonly DateTime T0 = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);
        const string Upload = "https://contosotv.blob.core.windows.net/trackvice?sv=2022-11-02&sr=c&sp=cw&sig=x";
        const string Sid = "4c2d8e1f0a9b7c6d5e4f3a2b1c0d9e8f";

        sealed class MemStore : ISessionStore
        {
            public readonly Dictionary<string, StoreEntry> Blobs = new Dictionary<string, StoreEntry>();
            public readonly Dictionary<string, byte[]> Data = new Dictionary<string, byte[]>();
            public int Puts, Lists;
            public Exception Fail;
            public string Name = "memory";

            public string Title { get { return Name; } }

            public void Put(string name, byte[] data, Dictionary<string, string> meta)
            {
                if (Fail != null) throw Fail;
                Puts++;
                StoreEntry e = new StoreEntry();
                e.Name = name;
                e.Size = data.Length;
                if (meta != null) foreach (KeyValuePair<string, string> kv in meta) e.Meta[kv.Key] = kv.Value;
                Blobs[name] = e;
                Data[name] = data;
            }

            public List<StoreEntry> List(string prefix)
            {
                Lists++;
                List<StoreEntry> l = new List<StoreEntry>();
                foreach (StoreEntry e in Blobs.Values) if (e.Name.StartsWith(prefix, StringComparison.Ordinal)) l.Add(e);
                return l;
            }

            public byte[] Get(string name)
            {
                byte[] b;
                if (!Data.TryGetValue(name, out b)) throw new StoreMissingException(name + " is not there.");
                return b;
            }
        }

        static Session S()
        {
            Session s = new Session();
            s.Computer = "CONTOSO-LT0500";
            s.ClockUtc = T0.AddHours(2);
            s.AppVersion = "2.9.2";
            s.SetInfo("Autopilot profile", "Contoso user-driven");
            Item i = new Item();
            i.Key = "contoso-vpn";
            i.Name = "Contoso VPN";
            i.Kind = Kinds.Win32App;
            i.PhaseKey = Phases.DeviceSetup;
            i.State = State.Succeeded;
            i.FirstUtc = T0;
            i.StartUtc = T0;
            i.LastUtc = T0.AddMinutes(10);
            i.EndUtc = T0.AddMinutes(10);
            s.Items.Add(i);
            return s;
        }

        public static void Run()
        {
            using (RSACryptoServiceProvider key = UpdateKeys.Create())
            using (RSACryptoServiceProvider other = UpdateKeys.Create())
            {
                Settings(key, other);
                Gate(key);
                Writer(key);
                Publish(key);
                Check(key);
            }
            Rules();
            Retry();
            Meta();
            Cache();
            Hosted();
        }

        static void Settings(RSACryptoServiceProvider key, RSACryptoServiceProvider other)
        {
            string pub = UpdateKeys.PublicKey(key);
            HistorySettings s;
            T.Eq("contosotv", HistorySettings.AccountOf(Upload), "flag: the account of an upload link");
            T.Eq("", HistorySettings.AccountOf(@"\\server\share"), "flag: no account for a share");
            T.Eq("", HistorySettings.AccountOf("https://tv.contoso.com/r/x?sig=1"), "flag: no account for a receiver");
            T.Check(HistorySettings.Refuse(null, pub, Upload, out s) != null && s == null, "flag: no file, no history records");
            byte[] on = HistoryFlag.Signed("ContosoTV", true, 400, key, T0);
            T.Check(HistorySettings.Refuse(on, pub, Upload, out s) == null && s.On && s.Days == 400, "flag: signed on for the account the agent uploads to");
            T.Check(HistorySettings.Refuse(HistoryFlag.Signed("fabrikamtv", true, 400, key, T0), pub, Upload, out s) != null, "flag: another storage account is refused");
            T.Check(HistorySettings.Refuse(HistoryFlag.Signed("contosotv", true, 400, other, T0), pub, Upload, out s) != null, "flag: another update key is refused");
            string text = Encoding.UTF8.GetString(on).Replace("\"on\"", "\"off\"");
            T.Check(HistorySettings.Refuse(Encoding.UTF8.GetBytes(text), pub, Upload, out s) != null, "flag: a changed file is refused");
            T.Check(HistorySettings.Refuse(Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(on).Replace("{", "{\"x\":\"1\",")), pub, Upload, out s) != null, "flag: a field it may not have is refused");
            T.Check(HistorySettings.Refuse(HistoryFlag.Signed("contosotv", false, 400, key, T0), pub, Upload, out s) == null && !s.On, "flag: off is followed");
            T.Check(HistorySettings.Refuse(on, pub, @"\\server\share\tv", out s) != null, "flag: never for a share");
        }

        static void Gate(RSACryptoServiceProvider key)
        {
            List<string> log = new List<string>();
            HistoryGate g = new HistoryGate(delegate (string l) { log.Add(l); });
            T.Check(!g.Allowed(T0), "gate: without an update key and link, off");
            byte[] file = null;
            g.PublicKey = UpdateKeys.PublicKey(key);
            g.Upload = Upload;
            g.Read = delegate { return file; };
            T.Check(!g.Allowed(T0), "gate: off while there is no file (an older TrackVice published none)");
            file = HistoryFlag.Signed("contosotv", true, 400, key, T0);
            T.Check(!g.Allowed(T0.AddMinutes(5)), "gate: read again only every 30 minutes");
            T.Check(g.Allowed(T0.AddMinutes(31)) && g.Reads == 2, "gate: on once the signed file is there");
            file = HistoryFlag.Signed("contosotv", true, 400, key, T0.AddDays(-1));
            T.Check(!g.Allowed(T0.AddMinutes(62)), "gate: an older file put back is refused");
            file = HistoryFlag.Signed("contosotv", false, 400, key, T0.AddDays(1));
            T.Check(!g.Allowed(T0.AddMinutes(93)), "gate: off when it says off");
            HistoryGate g2 = new HistoryGate(null);
            g2.PublicKey = UpdateKeys.PublicKey(key);
            g2.Upload = Upload;
            g2.Read = delegate { return HistoryFlag.Signed("contosotv", true, 400, key, T0); };
            g2.Allowed(T0);
            g2.Read = delegate { throw new StoreException("offline"); };
            T.Check(g2.Allowed(T0.AddHours(1)), "gate: a file that cannot be read now keeps what was read");
            T.Check(log.Count > 0, "gate: says why in the agent's log");
            T.Check(!HistoryGate.For("", "", Upload, null).Allowed(T0), "gate: an agent without update key and link writes none");
        }

        static void Writer(RSACryptoServiceProvider key)
        {
            MemStore st = new MemStore();
            HistoryWriter w = new HistoryWriter(st, Sid, null);
            bool allowed = false;
            w.Allowed = delegate { return allowed; };
            T.Check(!w.Cycle(S(), true, false, T0.AddHours(1)) && st.Puts == 0, "writer: nothing while the storage has no rule");
            T.Check(!w.Cycle(S(), true, true, T0.AddHours(2)) && st.Puts == 0, "writer: not on the last upload either");
            allowed = true;
            T.Check(w.Cycle(S(), true, false, T0.AddHours(3)) && st.Puts == 1, "writer: written once it is allowed");
        }

        static void Retry()
        {
            MemStore st = new MemStore();
            HistoryWriter w = new HistoryWriter(st, "ts-0a1b2c3d", null, true);
            st.Fail = new UploadException(UploadFault.Network, "no network");
            Session s = S();
            T.Check(!w.Cycle(s, false, true, T0.AddHours(1)) && w.Pending, "retry: the last upload's write failed and is pending");
            int sleeps = 0;
            int tries = 0;
            bool ok = w.Flush(s, delegate { tries++; if (tries == 2) st.Fail = null; return T0.AddHours(1); }, 3, delegate (TimeSpan t) { sleeps++; T.Check(t <= TimeSpan.FromSeconds(60), "retry: a short wait"); });
            T.Check(ok && st.Puts == 1 && !w.Pending, "retry: written on a later try");
            T.Eq(2, sleeps, "retry: waited before each try");
            MemStore bad = new MemStore();
            bad.Fail = new UploadException(UploadFault.Network, "no network");
            HistoryWriter wb = new HistoryWriter(bad, "ts-0a1b2c3d", null, true);
            wb.Cycle(s, false, true, T0);
            int n = 0;
            T.Check(!wb.Flush(s, delegate { n++; return T0; }, 3, null) && n == 3, "retry: at most three tries, then the agent ends");
            HistoryWriter idle = new HistoryWriter(new MemStore(), Sid, null, true);
            T.Check(idle.Flush(s, delegate { return T0; }, 3, delegate { throw new Exception("no wait"); }), "retry: nothing pending, no wait");
        }

        static void Meta()
        {
            Session s = S();
            string wide = new string('\u00E6', 120) + new string('\u6F22', 80);
            s.Computer = wide;
            s.SetInfo("Tenant", wide);
            s.SetInfo("Autopilot profile", wide);
            s.Items[0].State = State.Failed;
            s.Items[0].Name = wide;
            DeploymentRecord r = DeploymentRecord.Of(s, Sid, T0.AddHours(1), false);
            Dictionary<string, string> m = r.Meta();
            T.Check(DeploymentRecord.MetaBytes(m) <= DeploymentRecord.MaxMetaTotal, "meta: far below Azure's 8 KB, escaped, with names outside ASCII (" + DeploymentRecord.MetaBytes(m) + " bytes)");
            foreach (KeyValuePair<string, string> kv in m)
                T.Check(Uri.EscapeDataString(kv.Value).Length <= DeploymentRecord.MaxMetaBytes, "meta: " + kv.Key + " within its cap");
            T.Check(m["profile"].EndsWith(LiveViewText.Cut, StringComparison.Ordinal), "meta: a cut text ends with …");
            StringBuilder sb = new StringBuilder("xxxxxxxxxx");
            for (int k = 0; k < 200; k++) sb.Append("\uD83D\uDE00");
            string fit = DeploymentRecord.Fit(sb.ToString(), 60);
            bool split = false;
            for (int k = 0; k < fit.Length; k++)
            {
                if (char.IsHighSurrogate(fit[k]) && (k + 1 >= fit.Length || !char.IsLowSurrogate(fit[k + 1]))) split = true;
                if (char.IsLowSurrogate(fit[k]) && (k == 0 || !char.IsHighSurrogate(fit[k - 1]))) split = true;
            }
            T.Check(!split && Uri.EscapeDataString(fit).Length <= 60, "meta: a surrogate pair is never split");
            T.Eq("short", DeploymentRecord.Fit("short", 60), "meta: a short text stays");
            StoreEntry e = new StoreEntry();
            e.Name = DeploymentRecord.BlobName(Sid);
            foreach (KeyValuePair<string, string> kv in m) e.Meta[kv.Key] = kv.Value;
            T.Check(DeploymentRecord.FromEntry(e) != null, "meta: a cut record reads back");
            T.Eq(Encoding.UTF8.GetString(r.Json()).Contains(m["profile"]), true, "meta: the JSON has the same values");
        }

        static List<object> Others(int n)
        {
            List<object> l = new List<object>();
            for (int i = 0; i < n; i++) l.Add(SetupJson.Obj("enabled", true, "name", "other-" + i, "type", "Lifecycle", "definition", SetupJson.Obj()));
            return l;
        }

        static string Names(List<object> l)
        {
            List<string> n = new List<string>();
            foreach (object o in l) n.Add(Http.Str(o as Dictionary<string, object>, "name"));
            return string.Join(",", n.ToArray());
        }

        static void Rules()
        {
            bool skipped;
            List<object> have = Others(98);
            have.Add(Arm.CleanupRule(30));
            have.Add(LiveViewAccess.CleanupRule(7));
            List<object> l = Retention.Merge(have, 90, 7, true, out skipped);
            T.Check(skipped && l.Count == 100, "rules: at 100 rules the history rule is left out, not the setup");
            T.Check(Names(l).IndexOf(Retention.HistoryRule, StringComparison.Ordinal) < 0, "rules: no trackvice-history then");
            T.Check(Retention.Read(l).Sessions == 90, "rules: the sessions rule is still set");
            List<object> roomy = Retention.Merge(Others(5), 30, 0, false, out skipped);
            T.Check(!skipped && Retention.Read(roomy).History == Retention.HistoryDays, "rules: with room it is added");

            // Older customers: only trackvice-history is added, every other rule as it was.
            List<object> old = Others(3);
            Dictionary<string, object> cleanup = Arm.CleanupRule(180);
            old.Add(cleanup);
            bool full;
            List<object> m = Retention.MergeHistory(old, out full);
            T.Check(!full && m != null && m.Count == 5, "rules: history added for a customer of 2.9.1");
            T.Check(object.ReferenceEquals(m[3], cleanup) && Retention.Read(m).Sessions == 180, "rules: trackvice-cleanup is left as it was (180 days)");
            T.Eq("other-0,other-1,other-2," + Arm.RuleName + "," + Retention.HistoryRule, Names(m), "rules: other rules in their place");
            T.Check(Retention.MergeHistory(m, out full) == null && !full, "rules: nothing to change when it is there");
            List<object> changed = Retention.MergeHistory(new List<object> { Retention.HistoryRuleBody(), Arm.CleanupRule(30) }, out full);
            T.Check(changed == null, "rules: a rule as TrackVice makes it is kept");
            Dictionary<string, object> off = Retention.HistoryRuleBody();
            off["enabled"] = false;
            List<object> fixedUp = Retention.MergeHistory(new List<object> { off }, out full);
            T.Check(fixedUp != null && Retention.Read(fixedUp).History == Retention.HistoryDays, "rules: a rule turned off is set again");
            T.Check(Retention.MergeHistory(Others(100), out full) == null && full, "rules: no room at 100 rules");
        }

        static void Publish(RSACryptoServiceProvider key)
        {
            MemStore place = new MemStore();
            UpdateLocation l = new UpdateLocation();
            l.Account = "contosotv";
            l.WriteLink = "https://contosotv.blob.core.windows.net/trackvice-agent?sig=w";
            Func<string, ISessionStore> open = delegate { return place; };
            T.Check(!UpdateLocations.PublishHistory(l, key, T0, open) && place.Puts == 0, "publish: not known, so the file is left as it is");
            l.HistoryRule = true;
            T.Check(UpdateLocations.PublishHistory(l, key, T0, open) && place.Data.ContainsKey(HistorySettings.Name), "publish: on where the rule is known to be there");
            HistorySettings s;
            T.Check(HistorySettings.Refuse(place.Data[HistorySettings.Name], UpdateKeys.PublicKey(key), Upload, out s) == null && s.On, "publish: agents of the account follow it");
            l.HistoryRule = false;
            UpdateLocations.PublishHistory(l, key, T0.AddMinutes(1), open);
            T.Check(HistorySettings.Refuse(place.Data[HistorySettings.Name], UpdateKeys.PublicKey(key), Upload, out s) == null && !s.On, "publish: off where there was no room for the rule");
            place.Fail = new StoreException("refused");
            l.HistoryRule = true;
            T.Check(!UpdateLocations.PublishHistory(l, key, T0, open), "publish: a failure never stops the publish");

            OwnStorage own = new OwnStorage();
            own.Account = "contosohosted";
            own.RuleDays = 30;
            own.AgentWrite = "https://contosohosted.blob.core.windows.net/trackvice-agent?sig=w";
            List<UpdateLocation> ls = UpdateLocations.Derive(new List<UpdateCustomer>(), own, T0);
            UpdateLocation y = ls.Find(delegate (UpdateLocation x) { return x.IsYourStorage; });
            T.Check(y != null && y.HistoryRule == true && y.HistoryDays == 30, "publish: Hosted storage with its rule turns them on, kept as long as the uploads");
            own.RuleDays = 0;
            y = UpdateLocations.Derive(new List<UpdateCustomer>(), own, T0).Find(delegate (UpdateLocation x) { return x.IsYourStorage; });
            T.Check(y != null && !y.HistoryRule.HasValue, "publish: Hosted storage without a known rule leaves the file alone");
        }

        static void Check(RSACryptoServiceProvider key)
        {
            string pub = UpdateKeys.PublicKey(key);
            CheckLine none = SetupCheck.HistoryLine(SetupCheck.PlaceAzure, false, null, null, pub, Upload, null);
            T.Check(none.Level == CheckLevel.Warn && none.ActionId == SetupCheck.DoHistoryFix && none.Action == "Turn on history", "check: no file, history records off, with one button");
            byte[] on = HistoryFlag.Signed("contosotv", true, 400, key, T0);
            T.Eq(CheckLevel.Good, SetupCheck.HistoryLine(SetupCheck.PlaceAzure, false, on, null, pub, Upload, null).Level, "check: on");
            RetentionRules missing = Retention.Read(new List<object> { Arm.CleanupRule(30) });
            CheckLine bad = SetupCheck.HistoryLine(SetupCheck.PlaceAzure, false, on, null, pub, Upload, missing);
            T.Check(bad.Level == CheckLevel.Bad && bad.ActionId == SetupCheck.DoHistoryFix, "check: on but the rule is missing");
            T.Eq(CheckLevel.Warn, SetupCheck.HistoryLine(SetupCheck.PlaceAzure, false, HistoryFlag.Signed("contosotv", false, 400, key, T0), null, pub, Upload, null).Level, "check: off");
            CheckLine hosted = SetupCheck.HistoryLine(SetupCheck.PlaceOwn, true, null, null, pub, "https://contosohosted.blob.core.windows.net/tv-contoso?sig=x", null);
            T.Check(hosted.ActionId == SetupCheck.DoSecurity, "check: Hosted storage points at Check security");
            T.Check(SetupCheck.HistoryLine(SetupCheck.PlaceShare, false, null, null, pub, "", null) == null, "check: nothing for a share");
        }

        static void Cache()
        {
            HistoryCache.Clear();
            MemStore st = new MemStore();
            st.Name = "cache-" + Guid.NewGuid().ToString("N");
            HistoryWriter w = new HistoryWriter(st, Sid, null);
            w.Cycle(S(), true, false, T0.AddHours(1));
            AgentCatalog c = new AgentCatalog(st);
            int before = st.Lists;
            List<DeploymentRecord> a = c.History(T0.AddDays(-365), "Contoso");
            List<DeploymentRecord> b = c.History(T0.AddDays(-30), null);
            T.Check(a.Count == 1 && b.Count == 1, "cache: the records");
            T.Eq(1, st.Lists - before, "cache: listed once for a year and for 30 days");
            T.Check(a[0].Customer == "Contoso" && b[0].Customer != "Contoso", "cache: the customer of one call is not kept for the next");
            T.Eq(0, c.History(T0.AddDays(1), null).Count, "cache: filtered by the time asked");
            T.Eq(1, new AgentCatalog(st).History(T0.AddDays(-1), null).Count, "cache: a new catalog of the same store reads the cache");
            T.Eq(1, st.Lists - before, "cache: still one listing");
            HistoryCache.Clear();
            c.History(T0.AddDays(-1), null);
            T.Eq(2, st.Lists - before, "cache: read again once cleared or older than 10 minutes");
            HistoryCache.Clear();
        }

        static void Hosted()
        {
            OwnStorage own = new OwnStorage();
            own.Account = "contosohosted";
            own.RuleDays = 30;
            T.Check(Retention.InHosted("https://contosohosted.blob.core.windows.net/tv-contoso", own), "hosted: a container of Hosted storage");
            T.Check(!Retention.InHosted("https://contosotv.blob.core.windows.net/trackvice", own), "hosted: a customer's own storage is not");
            T.Check(Retention.HostedNote(own).Contains("30 days") && Retention.HostedNote(own).Contains(StorageSecurity.RuleName), "hosted: the note says the rule and the days");
            T.Eq("Hosted storage keeps history 30 days", Retention.HostedShort(own), "hosted: the short note");
        }
    }
}
