namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Security.Cryptography;
    using System.Text;

    // 2.8.1: a customer's update place that holds an older TrackVice (made by an older version months earlier) gets the
    // running one when the guide, New links or Check my setup find it; a newer one is kept; latest.json signed with
    // another key is replaced only after a question. And two customers' scripts that reach the same devices are found.
    public static partial class SetupWizardTests
    {
        public static void AgentPlaces()
        {
            PlaceJudge();
            ReuseOlder();
            ReuseNewer();
            ReuseSame();
            ReuseNoExe();
            ReuseOtherKey();
            ReuseDamaged();
            HostedOlder();
            CheckLines();
            Overlaps();
            OverlapsLive();
            ScriptNaming();
            ScriptPick();
            ScriptToIntune();
        }

        // Blobs of the storage accounts kept in memory: PUT, GET and HEAD of the files; the rest goes to inner.
        sealed class Blobs : IWeb
        {
            readonly IWeb inner;
            public readonly Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            public readonly List<WebCall> Calls = new List<WebCall>();

            public Blobs(IWeb inner) { this.inner = inner; }

            static string Key(string url)
            {
                int q = url.IndexOf('?');
                return q < 0 ? url : url.Substring(0, q);
            }

            public WebReply Send(WebCall c)
            {
                Calls.Add(c);
                string u = c.Url;
                if (u.Contains(".blob.core.windows.net/") && u.Contains("/agent/") && !u.Contains("comp=") && !u.Contains("restype="))
                {
                    string k = Key(u);
                    byte[] b;
                    if (c.Method == "PUT") { Files[k] = c.Body ?? new byte[0]; return new WebReply(201, ""); }
                    if (!Files.TryGetValue(k, out b)) return new WebReply(404, "");
                    if (c.Method == "HEAD") { WebReply h = new WebReply(200, ""); h.Headers["Content-Length"] = b.Length.ToString(); return h; }
                    return new WebReply(200, Encoding.UTF8.GetString(b));
                }
                return inner.Send(c);
            }

            public int Puts(string part)
            {
                int n = 0;
                foreach (WebCall c in Calls) if (c.Method == "PUT" && c.Url.Contains(part)) n++;
                return n;
            }

            public UpdateManifest Latest(string account)
            {
                byte[] b;
                return Files.TryGetValue("https://" + account + ".blob.core.windows.net/" + Arm.AgentFiles + "/" + UpdateManifest.Name, out b) ? UpdateManifest.Parse(b) : null;
            }

            // What an older TrackVice published there: its exe and latest.json, signed with key.
            public void Seed(string account, string version, byte[] exe, RSACryptoServiceProvider key, bool withExe)
            {
                Blobs into = this;
                MemoryPut p = new MemoryPut();
                UpdatePublisher.Publish(p, exe, version, key, Now.AddDays(-120));
                foreach (KeyValuePair<string, byte[]> kv in p.Files)
                {
                    if (!withExe && kv.Key.EndsWith(".exe", StringComparison.Ordinal)) continue;
                    into.Files["https://" + account + ".blob.core.windows.net/" + Arm.AgentFiles + "/" + kv.Key] = kv.Value;
                }
            }
        }

        sealed class MemoryPut : ISessionStore
        {
            public readonly Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>();
            public string Title { get { return "memory"; } }
            public void Put(string name, byte[] data, Dictionary<string, string> meta) { Files[name] = data; }
            public List<StoreEntry> List(string prefix) { return new List<StoreEntry>(); }
            public byte[] Get(string name) { return Files.ContainsKey(name) ? Files[name] : null; }
        }

        static RSACryptoServiceProvider Key(MemoryKeyStore keys)
        {
            bool made;
            return UpdateKeys.LoadOrCreate(keys, out made);
        }

        static byte[] Signed(string version, RSACryptoServiceProvider key)
        {
            MemoryPut p = new MemoryPut();
            UpdatePublisher.Publish(p, Exe, version, key, Now);
            return p.Files[UpdateManifest.Name];
        }

        static void PlaceJudge()
        {
            using (RSACryptoServiceProvider k = Key(new MemoryKeyStore()))
            using (RSACryptoServiceProvider other = Key(new MemoryKeyStore()))
            {
                string pub = UpdateKeys.PublicKey(k);
                Func<string, long, bool> there = delegate { return true; }, gone = delegate { return false; };
                T.Eq(PlaceFound.Nothing, AgentPlace.Judge(null, there, pub, "2.8.1", "x").Found, "place: nothing there");
                PlaceLook older = AgentPlace.Judge(Signed("2.2.0", k), there, pub, "2.8.1", "x");
                T.Check(older.Found == PlaceFound.Older && older.Version == "2.2.0" && older.Behind, "place: an older version is behind");
                T.Eq(PlaceFound.Same, AgentPlace.Judge(Signed("2.8.1", k), there, pub, "2.8.1", "x").Found, "place: the same with its exe");
                T.Eq(PlaceFound.NoExe, AgentPlace.Judge(Signed("2.8.1", k), gone, pub, "2.8.1", "x").Found, "place: the same without its exe");
                PlaceLook newer = AgentPlace.Judge(Signed("2.9.0", k), there, pub, "2.8.1", "x");
                T.Check(newer.Found == PlaceFound.Newer && !newer.Behind, "place: a newer version is not behind");
                T.Check(AgentPlace.LineFor(newer).Contains("never puts an older version there"), "place: and says it is kept");
                PlaceLook ok = AgentPlace.Judge(Signed("2.2.0", other), there, pub, "2.8.1", "x");
                T.Check(ok.Found == PlaceFound.OtherKey && ok.Version == "2.2.0" && !ok.Behind, "place: another key is not simply behind");
                PlaceLook unsigned = AgentPlace.Judge(Encoding.UTF8.GetBytes("{\"version\":\"2.0.4\"}"), there, pub, "2.8.1", "x");
                T.Check(unsigned.Found == PlaceFound.Damaged && unsigned.Behind, "place: an unsigned latest.json is damaged, and republished");
                T.Eq(PlaceFound.Damaged, AgentPlace.Judge(Encoding.UTF8.GetBytes("not json"), there, pub, "2.8.1", "x").Found, "place: garbage is damaged, not another key");
                UpdateManifest bad = new UpdateManifest();
                bad.Version = "2.2.0";
                bad.Sha256 = new string('A', 64);
                bad.Size = 10;
                bad.Blob = "agent/elsewhere.exe";
                bad.PublishedUtc = Now;
                bad.Sign(k);
                PlaceLook dmg = AgentPlace.Judge(bad.ToJson(), there, pub, "2.8.1", "x");
                T.Check(dmg.Found == PlaceFound.Damaged && AgentPlace.LineFor(dmg).Contains("damaged"), "place: signed with this PC's key but wrong is damaged");
                T.Check(SetupCheck.VersionLine(dmg, "2.8.1", null).Level == CheckLevel.Bad && SetupCheck.VersionLine(dmg, "2.8.1", null).ActionId == SetupCheck.DoPublish, "place: Check my setup offers Publish for it");
                bad.Sign(other);
                T.Eq(PlaceFound.OtherKey, AgentPlace.Judge(bad.ToJson(), there, pub, "2.8.1", "x").Found, "place: signed with another key stays another key");
                T.Check(AgentPlace.AskReplace("x", "2.8.1", "2.9.0").Contains("This is a downgrade: 2.9.0 there is newer than TrackVice 2.8.1"), "place: replacing a newer version of another key says it is a downgrade");
                T.Check(!AgentPlace.AskReplace("x", "2.8.1", "2.2.0").Contains("downgrade"), "place: an older one does not");
                PlaceLook hosted = AgentPlace.Judge(Signed("2.2.0", other), there, pub, "2.8.1", "contosotrackvice");
                hosted.Hosted = true;
                CheckLine hl = SetupCheck.VersionLine(hosted, "2.8.1", null);
                T.Check(!AgentPlace.MayReplace(hosted) && hl.ActionId.Length == 0 && hl.Detail.Contains("does not replace"), "place: Hosted storage with another key has no Publish and is never replaced");
                hosted.Hosted = false;
                T.Check(AgentPlace.MayReplace(hosted), "place: customer storage may be, after the question");
                PlaceLook newerOther = AgentPlace.Judge(Signed("2.9.0", other), there, pub, "2.8.1", "x");
                T.Check(newerOther.OtherIsNewer && SetupCheck.VersionLine(newerOther, "2.8.1", null).Detail.Contains("downgrade"), "place: Check my setup says a newer one of another key would be a downgrade");
                T.Check(AgentPlace.LineFor(ok).Contains(UpdateLocations.OtherKeyMarker), "place: its line says why");
            }
        }

        // A customer storage kit whose storage account northwindtrackvice is there, made months ago, with the web
        // keeping the blobs.
        static SetupWizardRun ReuseRun(out Kit k, out Blobs blobs, out StoragePlan plan)
        {
            k = new Kit("azure");
            blobs = new Blobs(new Answer(k.Web, "/providers/Microsoft.Storage/storageAccounts?", 200, "{\"value\":[" + AccountJson(CustomerAccount, "rg-trackvice") + "]}"));
            SetupWizardRun run = new SetupWizardRun(new SetupWizardState(), blobs, k.Secrets, k.Keys, k.Book);
            run.HostedOffered = true;
            Kit kit = k;
            run.Now = delegate { return Now; };
            run.SaveBook = delegate { kit.Saves++; };
            run.Choose("azure");
            Arm a = new Arm(blobs, delegate { return DemoWizardWeb.Token("user_impersonation"); });
            a.Pause = delegate { };
            plan = SetupStorage.PlanForCustomer(a, a.Subscriptions(), null, k.Book.All, "northwind");
            T.Check(plan.Existing != null && plan.Existing.Name == CustomerAccount, "reuse: the account that is there is found");
            T.Check(plan.Headline.StartsWith("Found the storage account " + CustomerAccount), "reuse: the guide says it uses it");
            return run;
        }

        static Arm ArmOf(Blobs blobs)
        {
            Arm a = new Arm(blobs, delegate { return DemoWizardWeb.Token("user_impersonation"); });
            a.Pause = delegate { };
            return a;
        }

        // The case of the customer: the account was set up with TrackVice 2.2, and the guide is run again with 2.8.1.
        static void ReuseOlder()
        {
            Kit k; Blobs blobs; StoragePlan plan;
            SetupWizardRun run = ReuseRun(out k, out blobs, out plan);
            using (RSACryptoServiceProvider key = Key(k.Keys)) blobs.Seed(CustomerAccount, "2.2.0", Encoding.ASCII.GetBytes("MZ TrackVice 2.2.0"), key, true);
            run.RunCustomerStorage(ArmOf(blobs), plan, Exe, "2.8.1");
            UpdateManifest m = blobs.Latest(CustomerAccount);
            T.Eq("2.8.1", m.Version, "reuse older: latest.json now names 2.8.1");
            using (RSACryptoServiceProvider key = Key(k.Keys)) T.Check(m.Verify(UpdateKeys.PublicKey(key)), "reuse older: signed with the update key of this PC");
            T.Eq(1, blobs.Puts("/agent/TrackVice-2.8.1.exe"), "reuse older: the exe of 2.8.1 is uploaded");
            SetupMade note = run.State.Made.Find(delegate (SetupMade x) { return x.Title == "TrackVice 2.8.1 is there for the devices"; });
            T.Check(note != null && note.Detail.Contains("replaced 2.2.0") && !note.WasThere, "reuse older: the checklist says it was published over 2.2.0: " + (note == null ? "" : note.Detail));
            T.Check(run.State.StorageDone, "reuse older: the storage step is done");
        }

        static void ReuseNewer()
        {
            Kit k; Blobs blobs; StoragePlan plan;
            SetupWizardRun run = ReuseRun(out k, out blobs, out plan);
            using (RSACryptoServiceProvider key = Key(k.Keys)) blobs.Seed(CustomerAccount, "2.9.0", Encoding.ASCII.GetBytes("MZ TrackVice 2.9.0"), key, true);
            run.RunCustomerStorage(ArmOf(blobs), plan, Exe, "2.8.1");
            T.Eq("2.9.0", blobs.Latest(CustomerAccount).Version, "reuse newer: the newer version is kept");
            T.Eq(0, blobs.Puts("/agent/TrackVice-") + blobs.Puts("/agent/latest.json"), "reuse newer: nothing is uploaded over it");
            SetupMade note = run.State.Made.Find(delegate (SetupMade x) { return x.Title == "TrackVice 2.9.0 is there for the devices"; });
            T.Check(note != null && note.Detail.Contains("newer than 2.8.1") && note.WasThere, "reuse newer: the checklist says it is kept");
        }

        static void ReuseSame()
        {
            Kit k; Blobs blobs; StoragePlan plan;
            SetupWizardRun run = ReuseRun(out k, out blobs, out plan);
            using (RSACryptoServiceProvider key = Key(k.Keys)) blobs.Seed(CustomerAccount, "2.8.1", Exe, key, true);
            run.RunCustomerStorage(ArmOf(blobs), plan, Exe, "2.8.1");
            T.Eq(0, blobs.Puts("/agent/TrackVice-") + blobs.Puts("/agent/latest.json"), "reuse same: nothing is published again");
            T.Check(run.State.Made.Exists(delegate (SetupMade x) { return x.Title == "TrackVice 2.8.1 is there for the devices" && x.Detail == "It was there already."; }), "reuse same: it was there already");
        }

        static void ReuseNoExe()
        {
            Kit k; Blobs blobs; StoragePlan plan;
            SetupWizardRun run = ReuseRun(out k, out blobs, out plan);
            using (RSACryptoServiceProvider key = Key(k.Keys)) blobs.Seed(CustomerAccount, "2.8.1", Exe, key, false);
            run.RunCustomerStorage(ArmOf(blobs), plan, Exe, "2.8.1");
            T.Eq(1, blobs.Puts("/agent/TrackVice-2.8.1.exe"), "reuse missing exe: the exe is uploaded again");
            T.Check(run.State.Made.Exists(delegate (SetupMade x) { return x.Detail.Contains("its exe was missing"); }), "reuse missing exe: and it says so");
        }

        // Another key: explained and stopped; replaced only when the person said yes (ReplaceOtherKey), as the window asks.
        static void ReuseOtherKey()
        {
            Kit k; Blobs blobs; StoragePlan plan;
            SetupWizardRun run = ReuseRun(out k, out blobs, out plan);
            using (RSACryptoServiceProvider other = Key(new MemoryKeyStore())) blobs.Seed(CustomerAccount, "2.2.0", Encoding.ASCII.GetBytes("MZ TrackVice 2.2.0"), other, true);
            Exception ex = Catch(delegate { run.RunCustomerStorage(ArmOf(blobs), plan, Exe, "2.8.1"); });
            T.Check(AgentPlace.IsOtherKey(ex), "other key: the guide stops with a question to ask");
            T.Check(ex != null && ex.Message.Contains(CustomerAccount) && ex.Message.Contains("2.2.0") && ex.Message.Contains(UpdateLocations.OtherKeyMarker), "other key: it says where and what: " + (ex == null ? "" : ex.Message));
            T.Check(!run.State.StorageDone, "other key: the step is not done");
            T.Eq("2.2.0", blobs.Latest(CustomerAccount).Version, "other key: nothing replaced without the question");
            T.Check(AgentPlace.AskReplace(ex.Message, "2.8.1", "2.2.0").Contains("stop updating"), "other key: the question says what happens to the agents of the other key");
            SetupProblem p = SetupErrorMap.Explain(ex, "set up the storage");
            T.Check(p != null, "other key: a No leaves an explained problem");

            run.ReplaceOtherKey = true;
            run.RunCustomerStorage(ArmOf(blobs), plan, Exe, "2.8.1");
            UpdateManifest m = blobs.Latest(CustomerAccount);
            using (RSACryptoServiceProvider key = Key(k.Keys)) T.Check(m.Version == "2.8.1" && m.Verify(UpdateKeys.PublicKey(key)), "other key: after yes, 2.8.1 signed with this PC's key");
            T.Check(run.State.StorageDone && run.State.Made.Exists(delegate (SetupMade x) { return x.Detail.Contains("signed with another signature"); }), "other key: and the checklist says what it replaced");
            run.StartOver();
            T.Check(!run.ReplaceOtherKey, "other key: the yes is for that run only");
        }

        static void ReuseDamaged()
        {
            Kit k; Blobs blobs; StoragePlan plan;
            SetupWizardRun run = ReuseRun(out k, out blobs, out plan);
            blobs.Files["https://" + CustomerAccount + ".blob.core.windows.net/" + Arm.AgentFiles + "/" + UpdateManifest.Name] = Encoding.UTF8.GetBytes("{\"version\":\"2.2.0\",\"sha2");
            run.RunCustomerStorage(ArmOf(blobs), plan, Exe, "2.8.1");
            T.Eq("2.8.1", blobs.Latest(CustomerAccount).Version, "reuse damaged: republished without a question");
            T.Check(run.State.Made.Exists(delegate (SetupMade x) { return x.Detail.Contains("was damaged"); }), "reuse damaged: and it says so");
        }

        // Hosted storage found again with an older version: the running one is published; another key is never replaced.
        static void HostedOlder()
        {
            Kit k = new Kit("azure");
            Blobs blobs = new Blobs(k.Web);
            Arm a = ArmOf(blobs);
            using (RSACryptoServiceProvider key = Key(k.Keys)) blobs.Seed("contosotrackvice", "2.2.0", Encoding.ASCII.GetBytes("MZ TrackVice 2.2.0"), key, true);
            OwnStorageRun r = HostedRun();
            r.Run(a, blobs, k.Keys, new MemorySecrets(), Exe, "2.8.1", Now, delegate { });
            T.Check(r.PublishedNow && r.Result.PublishedVersion == "2.8.1" && blobs.Latest("contosotrackvice").Version == "2.8.1", "hosted older: 2.8.1 is published over 2.2.0");
            T.Check(string.Join("\n", r.Done.ToArray()).Contains("replaced 2.2.0"), "hosted older: and it says so");

            Kit o = new Kit("azure");
            Blobs ob = new Blobs(o.Web);
            using (RSACryptoServiceProvider other = Key(new MemoryKeyStore())) ob.Seed("contosotrackvice", "2.2.0", Encoding.ASCII.GetBytes("MZ TrackVice 2.2.0"), other, true);
            OwnStorageRun r2 = HostedRun();
            r2.Run(ArmOf(ob), ob, o.Keys, new MemorySecrets(), Exe, "2.8.1", Now, delegate { });
            T.Check(!r2.PublishedNow && ob.Latest("contosotrackvice").Version == "2.2.0", "hosted other key: never replaced, it holds every customer's agents");
            T.Check(string.Join("\n", r2.Done.ToArray()).Contains("another update signature"), "hosted other key: and it says so");
        }

        static OwnStorageRun HostedRun()
        {
            OwnStorageRun r = new OwnStorageRun();
            AzureSubscription s = new AzureSubscription();
            s.Id = DemoSetupWeb.Sub;
            s.Name = "Contoso Production";
            r.Subscription = s;
            r.NewAccount = false;
            AzureAccount acct = new AzureAccount();
            acct.Id = Arm.AccountId(DemoSetupWeb.Sub, "rg-trackvice", "contosotrackvice");
            acct.Name = "contosotrackvice";
            acct.BlobEndpoint = "https://contosotrackvice.blob.core.windows.net/";
            r.Account = acct;
            return r;
        }

        static void CheckLines()
        {
            PlaceLook p = new PlaceLook();
            p.Found = PlaceFound.Older;
            p.Version = "2.2.0";
            p.Where = CustomerAccount;
            CheckLine l = SetupCheck.VersionLine(p, "2.8.1", null);
            T.Eq("The devices get TrackVice 2.2.0; this PC runs 2.8.1", l.Title, "check: the line names both versions");
            T.Check(l.Level == CheckLevel.Warn && l.ActionId == SetupCheck.DoPublish && l.Action == "Update\u2026", "check: older has Update\u2026");
            p.Found = PlaceFound.Same;
            p.Version = "2.8.1";
            l = SetupCheck.VersionLine(p, "2.8.1", null);
            T.Check(l.Title == "The devices get TrackVice 2.8.1; this PC runs 2.8.1" && l.Level == CheckLevel.Good && l.ActionId.Length == 0, "check: the same version needs nothing");
            p.Found = PlaceFound.Newer;
            p.Version = "2.9.0";
            l = SetupCheck.VersionLine(p, "2.8.1", null);
            T.Check(l.Level == CheckLevel.Good && l.ActionId.Length == 0 && l.Detail.Contains("kept"), "check: newer is kept, no Publish");
            p.Found = PlaceFound.NoExe;
            p.Version = "2.8.1";
            T.Check(SetupCheck.VersionLine(p, "2.8.1", null).Level == CheckLevel.Bad, "check: a missing exe needs fixing");
            p.Found = PlaceFound.OtherKey;
            p.Version = "2.2.0";
            l = SetupCheck.VersionLine(p, "2.8.1", null);
            T.Check(l.ActionId == SetupCheck.DoPublish && l.Detail.Contains("asks before"), "check: another key offers Publish, which asks");
            T.Eq(CheckLevel.Unknown, SetupCheck.VersionLine(null, "2.8.1", new Exception("x")).Level, "check: not readable");
            T.Eq("The devices get TrackVice 2.0.4; this PC runs 2.1.1", SetupCheck.PublishedLine("2.0.4", "2.1.1", null).Title, "check: the older call says the same");
        }

        static CustomerWay Way(string customer, string group, string scriptId, string tenant)
        {
            CustomerWays w = new CustomerWays();
            w.RecordIntune(customer, group, false, scriptId, tenant);
            return w.Find(customer);
        }

        const string TenantA = "6b1d3a5e-2f48-4c97-a0be-5d7e9f1c3a24", TenantB = "0c7e1f3a-2b5d-4e8f-9a1c-3d5e7f9b1c2e";
        const string ScriptA = "5e9b1c3d-7a2f-4b86-9d0e-3f4a5b6c7d8e", ScriptB = "8c2f4e6a-1b3d-4f5a-9e7c-0d2b4f6a8c1e";

        static void Overlaps()
        {
            const string group = "NW Test devices";
            List<CustomerWay> ways = new List<CustomerWay>();
            ways.Add(Way("Northwind", group, ScriptA, TenantA));
            ways.Add(Way("northwindtest", "nw  test devices", ScriptB, TenantA));
            ways.Add(Way("Fabrikam", group, "1a2b3c4d-1a2b-4c3d-8e9f-0a1b2c3d4e5f", TenantB));
            List<ScriptOverlap> all = ScriptOverlaps.Find(ways, null);
            T.Eq(1, all.Count, "overlap: one pair in one tenant");
            T.Eq("Northwind and northwindtest both send their agent to the same devices (the group NW Test devices). Remove one script or change its group (TrackVice agent \u00b7 Northwind or TrackVice agent \u00b7 northwindtest).", all[0].Text, "overlap: the sentence names both scripts");
            List<Dictionary<string, object>> listed = new List<Dictionary<string, object>>();
            listed.Add(ScriptJson(ScriptA, "TrackVice agent", "", ""));
            listed.Add(ScriptJson(ScriptB, "TrackVice agent", "", ""));
            ScriptOverlap named = ScriptOverlaps.Find(ways, null)[0];
            ScriptOverlaps.Name(named, listed);
            T.Check(named.Text.EndsWith("(both scripts are called TrackVice agent)."), "overlap: old names from Intune are said as they are: " + named.Text);
            List<ScriptOverlap> other = ScriptOverlaps.For(all, "NORTHWINDTEST");
            T.Check(other.Count == 1 && other[0].Customer == "northwindtest" && other[0].Other == "Northwind" && other[0].ScriptId == ScriptB, "overlap: each customer sees it, named first");
            T.Eq(0, ScriptOverlaps.For(all, "Fabrikam").Count, "overlap: another tenant is not involved");
            CheckLine l = ScriptOverlaps.Line(all[0]);
            T.Check(l.Level == CheckLevel.Bad && l.ActionId == ScriptOverlaps.DoOpenScripts && l.Detail.StartsWith(all[0].Text), "overlap: Check my setup line with a button");
            T.Check(ScriptOverlaps.RowText(all[0]).Contains("Remove one script"), "overlap: the Customers row");

            List<CustomerWay> diff = new List<CustomerWay>();
            diff.Add(Way("Northwind", group, ScriptA, TenantA));
            diff.Add(Way("northwindtest", "TrackVice - Autopilot devices", ScriptB, TenantA));
            T.Eq(0, ScriptOverlaps.Find(diff, null).Count, "overlap: other groups are fine");
            List<CustomerWay> one = new List<CustomerWay>();
            one.Add(Way("Northwind", group, ScriptA, TenantA));
            one.Add(Way("northwindtest", group, ScriptA, TenantA));
            T.Eq(0, ScriptOverlaps.Find(one, null).Count, "overlap: one script shared is not two scripts");
            List<CustomerWay> myself = new List<CustomerWay>();
            myself.Add(Way("Northwind", group, ScriptA, TenantA));
            CustomerWays mw = new CustomerWays();
            mw.RecordIntune("northwindtest", group, true, "", "");
            myself.Add(mw.Find("northwindtest"));
            T.Eq(0, ScriptOverlaps.Find(myself, null).Count, "overlap: a script added by hand is not known");

            // By the group's ID when the records have it: the same name can be two groups, and a renamed group is one.
            CustomerWays idw = new CustomerWays();
            idw.RecordIntune("Northwind", "NW Test devices", false, ScriptA, TenantA, "b3d1f6a2-5c8e-4e09-9a7b-1f2c3d4e5f60");
            idw.RecordIntune("northwindtest", "NW Test devices", false, ScriptB, TenantA, "c7e2a9b4-1d3f-4a68-8b5c-6e0f1a2b3c4d");
            T.Eq(0, ScriptOverlaps.Find(idw.All, null).Count, "overlap: two groups with one name are not one");
            idw.RecordIntune("northwindtest", "NW Test (renamed)", false, ScriptB, TenantA, "b3d1f6a2-5c8e-4e09-9a7b-1f2c3d4e5f60");
            T.Eq(1, ScriptOverlaps.Find(idw.All, null).Count, "overlap: one group ID under two names is one");
            T.Eq("b3d1f6a2-5c8e-4e09-9a7b-1f2c3d4e5f60", CustomerWays.Parse(idw.Text()).Find("northwindtest").IntuneGroupId, "overlap: the group ID is kept in the record");
            SetupWizardState st = new SetupWizardState();
            st.Customer = "Adatum";
            st.IntuneDone = true;
            st.GroupName = "Adatum devices";
            st.GroupId = "d1e2f3a4-5b6c-4d7e-8f90-a1b2c3d4e5f6";
            st.Destination = SetupDestinations.Azure;
            CustomerWays rec = new CustomerWays();
            rec.Record(st);
            T.Eq(st.GroupId, rec.Find("Adatum").IntuneGroupId, "overlap: Set up a customer records the group ID");

            // A record without its tenant takes the customer's.
            List<CustomerWay> old = new List<CustomerWay>();
            old.Add(Way("Northwind", group, "", ""));
            old.Add(Way("northwindtest", group, ScriptB, TenantA));
            T.Eq(0, ScriptOverlaps.Find(old, null).Count, "overlap: no tenant known, nothing said");
            T.Eq(1, ScriptOverlaps.Find(old, delegate (string n) { return TenantA; }).Count, "overlap: the customer's tenant fills it in");
        }

        static ScriptAssignment Target(TargetKind kind, string group)
        {
            ScriptAssignment a = new ScriptAssignment();
            a.Kind = kind;
            a.GroupId = group ?? "";
            return a;
        }

        static void OverlapsLive()
        {
            const string g1 = "b3d1f6a2-5c8e-4e09-9a7b-1f2c3d4e5f60", g2 = "c7e2a9b4-1d3f-4a68-8b5c-6e0f1a2b3c4d";
            Func<string, string> name = delegate (string id) { return id == g1 ? "NW Test devices" : "Kiosk devices"; };
            List<ScriptAssignment> a = new List<ScriptAssignment>(), b = new List<ScriptAssignment>();
            a.Add(Target(TargetKind.Group, g1));
            b.Add(Target(TargetKind.Group, g2));
            T.Eq(null, ScriptOverlaps.Shared(a, b, name), "overlap live: different groups");
            b.Add(Target(TargetKind.Group, g1.ToUpperInvariant()));
            T.Eq("the group NW Test devices", ScriptOverlaps.Shared(a, b, name), "overlap live: a group both include");
            List<ScriptAssignment> ex = new List<ScriptAssignment>();
            ex.Add(Target(TargetKind.Exclusion, g1));
            T.Eq(null, ScriptOverlaps.Shared(a, ex, name), "overlap live: an exclusion is not a target");
            List<ScriptAssignment> all = new List<ScriptAssignment>();
            all.Add(Target(TargetKind.AllDevices, ""));
            T.Eq("the group NW Test devices and All devices", ScriptOverlaps.Shared(a, all, name), "overlap live: All devices reaches the group");
            List<ScriptAssignment> allBut = new List<ScriptAssignment>();
            allBut.Add(Target(TargetKind.AllDevices, ""));
            allBut.Add(Target(TargetKind.Exclusion, g1));
            T.Eq(null, ScriptOverlaps.Shared(a, allBut, name), "overlap live: All devices that excludes the group does not reach it");
            List<ScriptAssignment> both = new List<ScriptAssignment>();
            both.Add(Target(TargetKind.Group, g1));
            both.Add(Target(TargetKind.Exclusion, g1));
            T.Eq(null, ScriptOverlaps.Shared(a, both, name), "overlap live: a group one script excludes is not shared");
            List<ScriptAssignment> users = new List<ScriptAssignment>();
            users.Add(Target(TargetKind.AllUsers, ""));
            T.Eq("the group NW Test devices and All users", ScriptOverlaps.Shared(a, users, name), "overlap live: All users reaches the devices of the group");
            T.Eq("All users", ScriptOverlaps.Shared(users, users, name), "overlap live: both to All users");

            ScriptOverlap o = new ScriptOverlap();
            o.Customer = "Northwind";
            o.Other = "northwindtest";
            o.ScriptId = ScriptA;
            o.OtherScriptId = ScriptB;
            o.Where = "recorded";
            ScriptOverlap c = ScriptOverlaps.Confirm(o, delegate (string id) { return id == ScriptA ? a : b; }, name);
            T.Check(c != null && c.Live && c.Where == "the group NW Test devices", "overlap live: confirmed in Intune");
            o.Where = "recorded";
            T.Eq(null, ScriptOverlaps.Confirm(o, delegate (string id) { if (id == ScriptB) throw new SetupException("gone", 404, "ResourceNotFound"); return a; }, name), "overlap live: the other script is gone");
            o.Live = false;
            T.Eq(null, ScriptOverlaps.Confirm(o, delegate (string id) { List<ScriptAssignment> x = new List<ScriptAssignment>(); x.Add(Target(TargetKind.Group, id == ScriptA ? g1 : g2)); return x; }, name), "overlap live: moved to another group");
            ScriptOverlap kept = ScriptOverlaps.Confirm(o, delegate (string id) { throw new SetupException("Made-up failure.", 503, "X"); }, name);
            T.Check(kept == o && !kept.Live, "overlap live: Intune not answering keeps what was recorded");
        }

        static Dictionary<string, object> ScriptJson(string id, string name, string description, string fileName)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["id"] = id;
            d["displayName"] = name;
            d["description"] = description;
            d["fileName"] = fileName;
            return d;
        }

        static void ScriptNaming()
        {
            T.Eq("TrackVice agent \u00b7 Northwind Traders", ScriptNames.Name(" Northwind Traders "), "script name: per customer");
            T.Eq("TrackVice agent", ScriptNames.Name(""), "script name: no customer, the old name");
            T.Check(ScriptNames.Name("Northwind").IndexOf("2.", StringComparison.Ordinal) < 0, "script name: no version in it");
            string d = ScriptNames.Description("Northwind", "https://northwindtrackvice.blob.core.windows.net/trackvice?sv=2022-11-02&si=upload&sr=c&sig=secret", "2.8.1", new DateTime(2026, 12, 11, 9, 0, 0, DateTimeKind.Utc));
            T.Eq("Installs the TrackVice agent during enrollment for Northwind. It uploads to the storage account northwindtrackvice (container trackvice) until 48 hours after the deployment, then removes itself. It installs the version published there. Made by TrackVice 2.8.1 on 11 Dec 2026.", d, "script description");
            T.Check(d.IndexOf("sig=", StringComparison.Ordinal) < 0 && d.IndexOf("secret", StringComparison.Ordinal) < 0, "script description: no token");
            T.Check(ScriptNames.Description(new string('x', 5000), "", "2.8.1", Now).Length <= ScriptNames.MaxDescription, "script description: under Intune's limit");
            T.Check(ScriptNames.Description("Fabrikam", @"\\FS01\TrackVice$\Uploads", "2.8.1", Now).Contains(@"\\FS01\TrackVice$\Uploads"), "script description: a share is named");
            FoundScript f = new FoundScript();
            f.Name = "TrackVice agent";
            f.Description = IntuneScripts.Description;
            T.Check(ScriptNames.Outdated(f, "Northwind"), "script name: the old one is outdated");
            f.Name = ScriptNames.Name("Northwind");
            f.Description = d;
            T.Check(!ScriptNames.Outdated(f, "Northwind"), "script name: the new one is not, whatever version made it");
            T.Check(ScriptNames.IsTrackVice("TrackVice agent", "") && ScriptNames.IsTrackVice("TrackVice agent \u00b7 X", "") && ScriptNames.IsTrackVice("Renamed", d) && !ScriptNames.IsTrackVice("Other script", "x"), "script name: TrackVice's scripts are known");
            f.Name = "TrackVice agent";
            f.Unsure = true;
            CheckLine l = SetupCheck.ScriptNameLine(f, "Northwind");
            T.Check(l != null && l.ActionId == SetupCheck.DoRenameScript && l.Detail.Contains("content and assignments stay") && l.Detail.Contains("only if"), "check: the old name offers Rename, name and description only");
            T.Check(SetupCheck.RenameQuestion(f, "Northwind").Contains("Only the name and description change"), "check: the question says so");
            f.Name = ScriptNames.Name("Northwind");
            f.Description = d;
            T.Eq(null, SetupCheck.ScriptNameLine(f, "Northwind"), "check: no line when it has the name");
        }

        static void ScriptPick()
        {
            List<Dictionary<string, object>> l = new List<Dictionary<string, object>>();
            l.Add(ScriptJson("a", "Something else", "", ""));
            l.Add(ScriptJson("b", "TrackVice agent", IntuneScripts.Description, "Install-TrackViceAgent-Fabrikam.ps1"));
            T.Eq(null, ScriptNames.Pick(l, "Northwind", ""), "pick: an old-named script of another customer is not taken");
            l.Add(ScriptJson("c", "TrackVice agent", IntuneScripts.Description, ""));
            FoundScript f = ScriptNames.Pick(l, "Northwind", "");
            T.Check(f != null && f.Id == "c" && f.Unsure, "pick: an old-named script with nothing to tell is found, as before, but unsure");
            l.Add(ScriptJson("d", "TrackVice agent", IntuneScripts.Description, "Install-TrackViceAgent-Northwind.ps1"));
            f = ScriptNames.Pick(l, "Northwind", "");
            T.Check(f.Id == "d" && !f.Unsure, "pick: an old-named script with this customer's file is it");
            l.Add(ScriptJson("e", "Renamed by hand", ScriptNames.Description("Northwind", "", "2.8.1", Now), ""));
            T.Eq("e", ScriptNames.Pick(l, "Northwind", "").Id, "pick: a description that names the customer");
            l.Add(ScriptJson("f", "TrackVice agent \u00b7 Northwind", "", ""));
            T.Eq("f", ScriptNames.Pick(l, "northwind", "").Id, "pick: the new name");
            T.Eq("b", ScriptNames.Pick(l, "Northwind", "B").Id, "pick: the ID this PC saved comes first");
            T.Eq("f", ScriptNames.Pick(l, "Northwind", "a").Id, "pick: a saved ID of a script that is not TrackVice's is not taken");
            T.Eq("b", ScriptNames.Pick(l, "Fabrikam", "").Id, "pick: Fabrikam's old script stays Fabrikam's");
        }

        // Set up a customer with a script of the customer from before 2.8.1: content kept, name and description changed;
        // a new customer next to another customer's old script gets a script of its own.
        static void ScriptToIntune()
        {
            List<WebCall> calls = new List<WebCall>();
            string list = "{\"value\":[{\"id\":\"" + ScriptA + "\",\"displayName\":\"TrackVice agent\",\"description\":\"" + IntuneScripts.Description + "\",\"fileName\":\"Install-TrackViceAgent-Northwind.ps1\"}]}";
            Func<WebCall, WebReply> answer = delegate (WebCall c)
            {
                calls.Add(c);
                if (c.Method == "GET" && c.Url.StartsWith(IntuneScripts.ScriptsUrl + "?$select", StringComparison.Ordinal)) return new WebReply(200, list);
                if (c.Method == "GET" && c.Url.EndsWith("/assignments", StringComparison.Ordinal)) return new WebReply(200, "{\"value\":[]}");
                if (c.Method == "GET" && c.Url.EndsWith("/groupAssignments", StringComparison.Ordinal)) return new WebReply(200, "{\"value\":[]}");
                if (c.Method == "PATCH") return new WebReply(204, "");
                if (c.Method == "POST" && c.Url == IntuneScripts.ScriptsUrl) return new WebReply(201, "{\"id\":\"" + ScriptB + "\"}");
                if (c.Method == "POST") return new WebReply(204, "");
                return new WebReply(404, "");
            };
            IntuneSetup api = new IntuneSetup(new FuncWeb(answer), delegate { return "t"; });
            AddCustomerRun r = new AddCustomerRun();
            r.Customer = "Northwind";
            r.Script = "Write-Output 'made-up'";
            r.Upload = "https://northwindtrackvice.blob.core.windows.net/trackvice?sig=x";
            r.Target = ScriptTarget.ChosenGroup;
            r.Chosen = null;
            r.AddScript = true;
            DirectoryGroupPick(r);
            r.MadeBy = "2.8.1";
            r.MadeUtc = Now;
            bool asked = false;
            r.ToIntune(api, delegate { asked = true; return false; });
            WebCall patch = calls.Find(delegate (WebCall c) { return c.Method == "PATCH"; });
            T.Check(asked && r.ScriptExisted && !r.ScriptReplaced && r.ScriptRenamed && r.ScriptId == ScriptA, "intune: the old script of the customer is found, its content kept");
            T.Check(patch != null && patch.Text.Contains("TrackVice agent \u00b7 Northwind") && patch.Text.Contains("for Northwind.") && patch.Text.IndexOf("scriptContent", StringComparison.Ordinal) < 0, "intune: only its name and description are changed");
            T.Eq("TrackVice agent \u00b7 Northwind", r.ScriptTitle, "intune: the name it has now");

            calls.Clear();
            AddCustomerRun n = new AddCustomerRun();
            n.Customer = "Fabrikam";
            n.Script = "Write-Output 'made-up'";
            n.AddScript = true;
            n.Target = ScriptTarget.ChosenGroup;
            DirectoryGroupPick(n);
            bool askedN = false;
            n.ToIntune(api, delegate { askedN = true; return true; });
            WebCall post = calls.Find(delegate (WebCall c) { return c.Method == "POST" && c.Url == IntuneScripts.ScriptsUrl; });
            T.Check(!askedN && !n.ScriptExisted && post != null && post.Text.Contains("TrackVice agent \u00b7 Fabrikam") && post.Text.Contains("for Fabrikam."), "intune: another customer's old script is left alone; a new one is made with its own name");
            T.Check(!calls.Exists(delegate (WebCall c) { return c.Method == "PATCH"; }), "intune: Northwind's script is not touched");
        }

        static void DirectoryGroupPick(AddCustomerRun r)
        {
            TenantGroup g = new TenantGroup();
            g.Id = "b3d1f6a2-5c8e-4e09-9a7b-1f2c3d4e5f60";
            g.Name = "NW Test devices";
            r.Chosen = g;
        }

        sealed class FuncWeb : IWeb
        {
            readonly Func<WebCall, WebReply> f;
            public FuncWeb(Func<WebCall, WebReply> f) { this.f = f; }
            public WebReply Send(WebCall c) { return f(c); }
        }
    }
}
