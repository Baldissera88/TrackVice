namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    // 3.0.2, package D: Clean up devices. A fake storage with the blobs of a few made-up devices of Contoso.
    public sealed class FakeCleanStore : ICleanStore
    {
        // container -> blob name -> metadata
        public readonly Dictionary<string, Dictionary<string, Dictionary<string, string>>> Blobs = new Dictionary<string, Dictionary<string, Dictionary<string, string>>>();
        public readonly List<string> Deleted = new List<string>();
        public Func<string, string, CleanStoreException> Fault;
        public CleanStoreException CheckFault;
        public int Checks;

        public void Put(string container, string name, params string[] meta)
        {
            Dictionary<string, Dictionary<string, string>> c;
            if (!Blobs.TryGetValue(container, out c)) Blobs[container] = c = new Dictionary<string, Dictionary<string, string>>();
            Dictionary<string, string> m = new Dictionary<string, string>();
            for (int i = 0; i + 1 < meta.Length; i += 2) m[meta[i]] = meta[i + 1];
            c[name] = m;
        }

        public bool Has(string container, string name)
        {
            Dictionary<string, Dictionary<string, string>> c;
            return Blobs.TryGetValue(container, out c) && c.ContainsKey(name);
        }

        public int Count(string container)
        {
            Dictionary<string, Dictionary<string, string>> c;
            return Blobs.TryGetValue(container, out c) ? c.Count : 0;
        }

        public void Check()
        {
            Checks++;
            if (CheckFault != null) throw CheckFault;
        }

        public List<StoreEntry> List(string container, string prefix)
        {
            List<StoreEntry> l = new List<StoreEntry>();
            Dictionary<string, Dictionary<string, string>> c;
            if (!Blobs.TryGetValue(container, out c)) return l;
            foreach (KeyValuePair<string, Dictionary<string, string>> kv in c)
            {
                if (!kv.Key.StartsWith(prefix, StringComparison.Ordinal)) continue;
                StoreEntry e = new StoreEntry();
                e.Name = kv.Key;
                e.ModifiedUtc = V302CleanUpTests.Now.AddDays(-30);
                string upd;
                if (kv.Value.TryGetValue("updated", out upd)) e.ModifiedUtc = DateTime.Parse(upd, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal);
                foreach (KeyValuePair<string, string> m in kv.Value) e.Meta[m.Key] = m.Value;
                l.Add(e);
            }
            return l;
        }

        public bool Delete(string container, string name)
        {
            if (Fault != null)
            {
                CleanStoreException f = Fault(container, name);
                if (f != null) throw f;
            }
            Dictionary<string, Dictionary<string, string>> c;
            if (!Blobs.TryGetValue(container, out c) || !c.Remove(name)) return false;
            Deleted.Add(container + "/" + name);
            return true;
        }
    }

    sealed class FakeLocal : ICleanLocal
    {
        public int Recent = 2, Rows = 3, Logs = 1;
        public readonly List<string> Forgotten = new List<string>();
        public List<string> Left = new List<string>();

        public CleanLocalCounts Count(string customer, IList<string> devices)
        {
            CleanLocalCounts c = new CleanLocalCounts();
            c.Recent = Recent;
            c.ListRows = Rows;
            c.LogCopies = Logs;
            return c;
        }

        public List<string> Forget(string customer, IList<string> devices)
        {
            Forgotten.AddRange(devices);
            return Left;
        }
    }

    public static class V302CleanUpTests
    {
        public static readonly DateTime Now = new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc);
        const string Sess = "trackvice", Agent = "trackvice-agent", Live = "trackvice-live";

        static string Did(int n)
        {
            return n.ToString("x32");
        }

        // One device: its session, logs, a diagnostics bundle, a live summary, a request and a history record.
        static void Device(FakeCleanStore s, string name, string id, int did, int ageDays)
        {
            string updated = Now.AddDays(-ageDays).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");
            s.Put(Sess, "sessions/" + id + ".json.gz", "computer", name, "updated", updated, "items", "10", "done", "10", "failed", "0", "active", "0", "liveid", Did(did));
            s.Put(Sess, "logs/" + id + ".zip");
            s.Put(Sess, "logs/" + id + "-diagnostics-5b6c7d8e.zip");
            s.Put(Sess, "history/" + id + ".json", "computer", name);
            s.Put(Live, "d/" + Did(did) + ".json");
            s.Put(Agent, "agent/requests/" + id + ".json");
        }

        static FakeCleanStore Store()
        {
            FakeCleanStore s = new FakeCleanStore();
            Device(s, "NWIND-1", "nwind-1", 1, 40);
            Device(s, "NWIND-10", "nwind-10", 2, 40);
            Device(s, "NWIND-62132", "nwind-62132", 3, 20);
            Device(s, "CONTOSO-LT0417", "contoso-lt0417", 4, 0);
            // Not TrackVice's, and not a device's: never listed for a delete.
            s.Put(Sess, "sessions/readme.txt");
            s.Put(Sess, "sessions/nwind-1.json.gz.meta");
            s.Put(Sess, "logs/notes/nwind-1.zip");
            s.Put(Sess, "other/nwind-1.json.gz", "computer", "NWIND-1");
            s.Put(Agent, "agent/latest.json");
            return s;
        }

        static CleanInventory Read(FakeCleanStore s)
        {
            return CleanInventory.Read(s, CleanTarget.CustomerStorage("stcontosotv01"));
        }

        static List<CleanDevice> Pick(CleanInventory inv, params string[] names)
        {
            List<CleanDevice> all = inv.Devices(Now), l = new List<CleanDevice>();
            foreach (CleanDevice d in all) if (Array.IndexOf(names, d.Name) >= 0) l.Add(d);
            return l;
        }

        public static void Run()
        {
            Patterns();
            DateRule();
            DevicesRead();
            PlanCounts();
            Prefix();
            Confirm();
            Failures();
            Refused();
            Hosted();
            Local();
            Texts();
            Palette();
        }

        static void Patterns()
        {
            T.Check(CleanUp.Like("NWIND-62132", "NWIND-*"), "NWIND-* matches");
            T.Check(CleanUp.Like("nwind-1", "NWIND-*"), "case is ignored");
            T.Check(CleanUp.Like("NWIND-62132", "*-62132"), "*-62132 matches");
            T.Check(!CleanUp.Like("NWIND-62133", "*-62132"), "*-62132 does not match another number");
            T.Check(CleanUp.Like("CONTOSO-LT0417", "*LT04??"), "? is one character");
            T.Check(!CleanUp.Like("CONTOSO-LT0417", "CONTOSO"), "no * means the whole name");
            T.Check(CleanUp.Like("CONTOSO", "contoso"), "no * is the same name");
            T.Check(!CleanUp.Like("NWIND-1", ""), "no pattern matches nothing");
            T.Check(!CleanUp.Like("NWIND-1", "   "), "a blank pattern matches nothing");
            T.Check(CleanUp.Like("NWIND-1", "*"), "* matches everything the user typed");
            FakeCleanStore s = Store();
            CleanInventory inv = Read(s);
            CleanPick pick = new CleanPick();
            pick.Pattern = "NWIND-*";
            List<CleanDevice> got = new List<CleanDevice>(), refused = new List<CleanDevice>();
            pick.Resolve(inv.Devices(Now), Now, got, refused);
            T.Eq(3, got.Count, "the pattern picks the three NWIND devices");
            pick = new CleanPick();
            got.Clear();
            pick.Resolve(inv.Devices(Now), Now, got, refused);
            T.Eq(0, got.Count, "no rule and nothing ticked picks nothing");
        }

        static void DateRule()
        {
            FakeCleanStore s = Store();
            CleanInventory inv = Read(s);
            CleanPick pick = new CleanPick();
            pick.Before = Now.AddDays(-10);
            List<CleanDevice> got = new List<CleanDevice>(), refused = new List<CleanDevice>();
            pick.Resolve(inv.Devices(Now), Now, got, refused);
            T.Eq(3, got.Count, "last seen before the date: the three older devices");
            T.Check(!got.Exists(delegate (CleanDevice d) { return d.Name == "CONTOSO-LT0417"; }), "the device seen today is not picked");
            // A pattern and a date together are one list, each device once.
            pick.Pattern = "NWIND-1*";
            got.Clear();
            pick.Resolve(inv.Devices(Now), Now, got, refused);
            T.Eq(3, got.Count, "date and pattern together pick each device once");
        }

        static void DevicesRead()
        {
            FakeCleanStore s = Store();
            CleanInventory inv = Read(s);
            List<CleanDevice> all = inv.Devices(Now);
            T.Eq(4, all.Count, "four devices in the storage");
            T.Eq("CONTOSO-LT0417", all[0].Name, "newest first");
            T.Eq("Done", all[0].State, "the state of the newest session");
            T.Check(all[0].Active(Now), "seen today is still deploying");
            T.Check(!all[1].Active(Now), "seen 20 days ago is not");
            T.Eq(1, s.Checks, "the store is checked once before it is read");
        }

        static void PlanCounts()
        {
            FakeCleanStore s = Store();
            CleanInventory inv = Read(s);
            CleanUpPlan p = CleanUpPlan.Build(inv, "Contoso", Pick(inv, "NWIND-1", "NWIND-62132"), new FakeLocal(), false);
            T.Eq(2, p.Step(CleanKinds.Sessions).Found, "2 sessions");
            T.Eq(4, p.Step(CleanKinds.Logs).Found, "2 log zips and 2 diagnostics bundles");
            T.Eq(2, p.Step(CleanKinds.Live).Found, "2 live summaries");
            T.Eq(2, p.Step(CleanKinds.Requests).Found, "2 diagnostics requests");
            T.Eq(2, p.Step(CleanKinds.History).Found, "2 history records are found");
            T.Check(!p.Step(CleanKinds.History).Selected, "history records are not ticked by default");
            T.Eq(6, p.LocalCounts.Total, "what this PC keeps is counted");
            T.Eq("Delete 2 devices' data", p.DeleteButton, "the button says what is deleted");
            T.Eq("Delete 1 device's data", CleanUpPlan.Build(inv, "Contoso", Pick(inv, "NWIND-1"), null, false).DeleteButton, "one device");
            T.Check(p.Summary().IndexOf("history") < 0, "the summary leaves out history records that are not ticked");
            T.Eq(0, s.Deleted.Count, "the plan deletes nothing");
            CleanUpPlan withHistory = CleanUpPlan.Build(inv, "Contoso", Pick(inv, "NWIND-1"), null, true);
            T.Check(withHistory.Step(CleanKinds.History).Selected, "history is ticked when the box is");
            T.Eq(0, CleanUpPlan.Build(inv, "Contoso", new List<CleanDevice>(), null, false).Step(CleanKinds.Sessions).Found, "no device, no blob");
        }

        static void Prefix()
        {
            FakeCleanStore s = Store();
            CleanInventory inv = Read(s);
            CleanUpPlan p = CleanUpPlan.Build(inv, "Contoso", Pick(inv, "NWIND-1"), null, true);
            T.Eq(1, p.Step(CleanKinds.Sessions).Found, "NWIND-1 has one session, not those of NWIND-10");
            T.Eq(2, p.Step(CleanKinds.Logs).Found, "NWIND-1 has its zip and its bundle only");
            CleanUpRun.Run(p, s, null, null);
            T.Check(!s.Has(Sess, "sessions/nwind-1.json.gz"), "the session of NWIND-1 is deleted");
            T.Check(s.Has(Sess, "sessions/nwind-10.json.gz"), "the session of NWIND-10 stays");
            T.Check(s.Has(Sess, "logs/nwind-10.zip") && s.Has(Sess, "logs/nwind-10-diagnostics-5b6c7d8e.zip"), "the logs of NWIND-10 stay");
            T.Check(s.Has(Sess, "history/nwind-10.json") && !s.Has(Sess, "history/nwind-1.json"), "only the history record of NWIND-1 goes");
            T.Check(s.Has(Live, "d/" + Did(2) + ".json") && !s.Has(Live, "d/" + Did(1) + ".json"), "only the live summary of NWIND-1 goes");
            T.Check(s.Has(Agent, "agent/requests/nwind-10.json") && !s.Has(Agent, "agent/requests/nwind-1.json"), "only the request of NWIND-1 goes");
            T.Check(s.Has(Sess, "sessions/readme.txt") && s.Has(Sess, "sessions/nwind-1.json.gz.meta") && s.Has(Sess, "logs/notes/nwind-1.zip") && s.Has(Sess, "other/nwind-1.json.gz") && s.Has(Agent, "agent/latest.json"), "nothing that is not TrackVice's data of the device is deleted");
            T.Eq(6, s.Deleted.Count, "six blobs went");
            T.Check(p.Step(CleanKinds.Sessions).State == CleanState.Done, "the step is done");
        }

        static void Confirm()
        {
            T.Check(CleanUp.Confirms("Contoso", "Contoso"), "the name confirms");
            T.Check(CleanUp.Confirms("  Contoso ", "Contoso"), "spaces around it do not matter");
            T.Check(!CleanUp.Confirms("contoso", "Contoso"), "the case must be the same");
            T.Check(!CleanUp.Confirms("Contoso Ltd", "Contoso"), "more text does not confirm");
            T.Check(!CleanUp.Confirms("Con toso", "Contoso"), "a space inside does not confirm");
            T.Check(!CleanUp.Confirms("", "Contoso"), "nothing typed does not confirm");
            T.Check(!CleanUp.Confirms("Contoso", ""), "no customer name confirms nothing");
        }

        static void Failures()
        {
            FakeCleanStore s = Store();
            CleanInventory inv = Read(s);
            CleanUpPlan p = CleanUpPlan.Build(inv, "Contoso", Pick(inv, "NWIND-1", "NWIND-10", "NWIND-62132"), null, false);
            s.Fault = delegate (string c, string n) { return n == "logs/nwind-10.zip" ? new CleanStoreException("Azure could not delete logs/nwind-10.zip (HTTP 409, LeaseIdMissing).", 409, "LeaseIdMissing") : null; };
            CleanUpRun.Run(p, s, null, null);
            CleanStep logs = p.Step(CleanKinds.Logs);
            T.Eq(CleanState.Failed, logs.State, "the logs step failed");
            T.Eq(5, logs.Deleted, "five of six log blobs were deleted");
            T.Eq(1, logs.Remaining.Count, "one is left");
            T.Check(logs.Result.StartsWith("Deleted 5 of 6."), "the result says deleted 5 of 6: " + logs.Result);
            T.Check(logs.Result.IndexOf("LeaseIdMissing") > 0, "the result says why");
            T.Check(p.Step(CleanKinds.Sessions).State == CleanState.Done, "the other steps still ran");
            T.Eq(1, s.Count(Live), "the live summaries of the three went, the fourth stays");
            T.Check(p.AnyFailed, "the plan has a failed step");
            // Retry runs only what failed.
            int before = s.Deleted.Count;
            s.Fault = null;
            CleanUpRun.Retry(p, CleanKinds.Logs, s, null, null);
            T.Eq(CleanState.Done, logs.State, "Retry finished the step");
            T.Eq(1, s.Deleted.Count - before, "Retry deleted the one blob that was left");
            T.Eq(6, logs.Deleted, "6 of 6 now");
            // A blob that is gone already is not a failure.
            FakeCleanStore s2 = Store();
            CleanInventory inv2 = Read(s2);
            CleanUpPlan p2 = CleanUpPlan.Build(inv2, "Contoso", Pick(inv2, "NWIND-1"), null, false);
            s2.Blobs[Sess].Remove("logs/nwind-1.zip");
            CleanUpRun.Run(p2, s2, null, null);
            T.Eq(CleanState.Done, p2.Step(CleanKinds.Logs).State, "a blob that is gone already is not a failure");
            // A running step shows progress.
            FakeCleanStore s3 = Store();
            CleanInventory inv3 = Read(s3);
            CleanUpPlan p3 = CleanUpPlan.Build(inv3, "Contoso", Pick(inv3, "NWIND-1"), null, false);
            List<string> seen = new List<string>();
            CleanUpRun.Run(p3, s3, null, delegate (CleanStep x) { seen.Add(x.Kind); });
            T.Check(seen.Contains(CleanKinds.Sessions) && seen.Contains(CleanKinds.Logs), "progress is reported per step");
            T.Check(!seen.Contains(CleanKinds.History), "a step that is not ticked does not run");
        }

        static void Refused()
        {
            // A refused link before anything is deleted: nothing is deleted, and the text says what to do.
            FakeCleanStore s = Store();
            CleanInventory inv = Read(s);
            CleanUpPlan p = CleanUpPlan.Build(inv, "Contoso", Pick(inv, "NWIND-1"), new FakeLocal(), false);
            s.CheckFault = new CleanStoreException("Azure refused the link (AuthorizationPermissionMismatch).", 403, "AuthorizationPermissionMismatch");
            FakeLocal local = new FakeLocal();
            CleanUpRun.Run(p, s, local, null);
            T.Eq(0, s.Deleted.Count, "a refused link deletes nothing");
            T.Check(p.Blocked.IndexOf("Sign in") > 0 && p.Blocked.IndexOf("Retry") > 0, "the text says what to do: " + p.Blocked);
            T.Check(p.Blocked.IndexOf("stcontosotv01") > 0, "the text names the account");
            T.Eq(0, local.Forgotten.Count, "this PC forgets nothing while the storage refuses");
            T.Check(p.AnyFailed, "the steps wait for Retry");
            // Retry after the sign-in works.
            s.CheckFault = null;
            CleanUpRun.Run(p, s, local, null);
            T.Eq(CleanState.Done, p.Step(CleanKinds.Sessions).State, "Retry runs after the sign-in");
            T.Eq("", p.Blocked, "and nothing blocks any more");
            // The link is refused in the middle: the rest is not tried.
            FakeCleanStore s2 = Store();
            CleanInventory inv2 = Read(s2);
            CleanUpPlan p2 = CleanUpPlan.Build(inv2, "Contoso", Pick(inv2, "NWIND-1", "NWIND-10"), null, false);
            int n = 0;
            s2.Fault = delegate (string c, string name) { return ++n == 3 ? new CleanStoreException("Azure refused the link (AuthenticationFailed).", 403, "AuthenticationFailed") : null; };
            CleanUpRun.Run(p2, s2, null, null);
            T.Eq(2, s2.Deleted.Count, "two blobs went, then the link was refused");
            T.Check(p2.Blocked.Length > 0, "the plan is blocked");
            T.Eq(CleanState.Failed, p2.Step(CleanKinds.Logs).State, "the step that was running failed");
            T.Eq(CleanState.Failed, p2.Step(CleanKinds.Sessions).State, "later steps were not tried");
            T.Check(p2.Step(CleanKinds.Sessions).Problems[0].StartsWith("Not tried."), "and say so");
            s2.Fault = null;
            CleanUpRun.Run(p2, s2, null, null);
            T.Check(!p2.AnyFailed && s2.Count(Sess) == s2.Count(Sess), "Retry finishes the rest");
            T.Check(!s2.Has(Sess, "sessions/nwind-10.json.gz"), "after Retry the sessions are gone");
            // An expired link says so.
            CleanStoreException exp = new CleanStoreException("The link has expired.", 403, "AuthenticationFailed");
            T.Check(CleanText.Refused(CleanTarget.CustomerStorage("stcontosotv01"), exp).IndexOf("expired") > 0, "an expired link is called expired");
            T.Check(CleanText.Refused(CleanTarget.HostedStorage("tv-contoso"), new CleanStoreException("x", 401, "")).IndexOf("Hosted storage") > 0, "Hosted storage is named for Hosted");
            T.Check(CleanText.Refused(CleanTarget.CustomerStorage("stcontosotv01"), new CleanStoreException("x", 403, "AuthorizationFailure")).IndexOf("Networking") > 0, "a network block points to Networking");
            T.Check(CleanText.Refused(CleanTarget.CustomerStorage("stcontosotv01"), new CleanStoreException("x", 403, "")).IndexOf("Hosted") < 0, "customer storage never says Hosted storage");
        }

        static void Hosted()
        {
            FakeCleanStore s = new FakeCleanStore();
            s.Put("tv-contoso", "sessions/nwind-1.json.gz", "computer", "NWIND-1", "liveid", Did(1));
            s.Put("tv-contoso", "logs/nwind-1.zip");
            s.Put("tv-contoso", "history/nwind-1.json", "computer", "NWIND-1");
            s.Put("tv-contoso", "sessions/nwind-2.json.gz", "computer", "NWIND-2");
            CleanInventory inv = CleanInventory.Read(s, CleanTarget.HostedStorage("tv-contoso"));
            CleanUpPlan p = CleanUpPlan.Build(inv, "Contoso", Pick(inv, "NWIND-1"), null, false);
            T.Eq(1, p.Step(CleanKinds.Sessions).Found, "Hosted: one session");
            T.Eq(1, p.Step(CleanKinds.Logs).Found, "Hosted: one log");
            T.Eq(0, p.Step(CleanKinds.Live).Found, "Hosted: no live summaries are looked for");
            T.Eq(0, p.Step(CleanKinds.Requests).Found, "Hosted: no requests are looked for");
            CleanUpRun.Run(p, s, null, null);
            T.Eq(2, s.Count("tv-contoso"), "Hosted: the other device and the history record stay");
        }

        static void Local()
        {
            FakeCleanStore s = Store();
            CleanInventory inv = Read(s);
            CleanUpPlan p = CleanUpPlan.Build(inv, "Contoso", Pick(inv, "NWIND-1"), new FakeLocal(), false);
            FakeLocal local = new FakeLocal();
            CleanUpRun.Run(p, s, local, null);
            T.Eq(1, local.Forgotten.Count, "this PC forgets the device");
            T.Eq(CleanState.Done, p.Local.State, "the local step is done");
            // A real folder of this PC.
            string root = Path.Combine(Path.GetTempPath(), "tv302-clean-" + Guid.NewGuid().ToString("N"));
            try
            {
                string logs = Path.Combine(root, "Logs");
                Directory.CreateDirectory(Path.Combine(logs, "NWIND-1-aaaa"));
                Directory.CreateDirectory(Path.Combine(logs, "NWIND-10-bbbb"));
                File.WriteAllText(Path.Combine(logs, "NWIND-1-aaaa", "a.log"), "x");
                File.WriteAllText(Path.Combine(logs, "NWIND-10-bbbb", "a.log"), "x");
                RecentStore recent = new RecentStore(null);
                RecentDevice r1 = new RecentDevice(); r1.Source = RecentSources.Agent; r1.Customer = "Contoso"; r1.Device = "NWIND-1"; r1.Id = "sessions/nwind-1.json.gz"; r1.LastSeenUtc = Now;
                RecentDevice r2 = new RecentDevice(); r2.Source = RecentSources.Agent; r2.Customer = "Fabrikam"; r2.Device = "NWIND-1"; r2.Id = "sessions/other.json.gz"; r2.LastSeenUtc = Now;
                RecentDevice r3 = new RecentDevice(); r3.Source = RecentSources.Agent; r3.Customer = "Contoso"; r3.Device = "NWIND-10"; r3.Id = "sessions/nwind-10.json.gz"; r3.LastSeenUtc = Now;
                recent.Touch(r1); recent.Touch(r2); recent.Touch(r3);
                OverviewListCache cache = new OverviewListCache(Path.Combine(root, "OverviewLists"));
                List<RemoteDeployment> rows = new List<RemoteDeployment>();
                foreach (string n in new string[] { "NWIND-1", "NWIND-10" })
                {
                    RemoteDeployment d = new RemoteDeployment();
                    d.Device = n; d.User = ""; d.Profile = ""; d.StateText = ""; d.Detail = ""; d.LastUtc = Now;
                    rows.Add(d);
                }
                cache.Save("Contoso", OverviewKinds.Agents, rows, Now);
                HiddenDevices hidden = new HiddenDevices(null);
                hidden.Hide("Contoso", new string[] { "NWIND-1" });
                CleanLocalPc pc = new CleanLocalPc(recent, cache, logs, hidden);
                string[] one = new string[] { "NWIND-1" };
                CleanLocalCounts c = pc.Count("Contoso", one);
                T.Eq(1, c.Recent, "one recent device of this customer");
                T.Eq(1, c.ListRows, "one row of the list");
                T.Eq(1, c.LogCopies, "one local copy: not that of NWIND-10");
                T.Eq(1, c.Hidden, "and it was hidden");
                List<string> left = pc.Forget("Contoso", one);
                T.Eq(0, left.Count, "nothing left over");
                T.Eq(2, recent.All.Count, "the other customer's NWIND-1 and NWIND-10 stay in the recent devices");
                T.Check(!Directory.Exists(Path.Combine(logs, "NWIND-1-aaaa")) && Directory.Exists(Path.Combine(logs, "NWIND-10-bbbb")), "only the copy of NWIND-1 is deleted");
                DateTime at;
                List<RemoteDeployment> kept = cache.Load("Contoso", OverviewKinds.Agents, Now, out at);
                T.Check(kept != null && kept.Count == 1 && kept[0].Device == "NWIND-10", "the list keeps NWIND-10 only");
                T.Eq(0, hidden.Count("Contoso"), "a device that was deleted is no longer in the hidden list");
            }
            finally
            {
                try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch (Exception) { }
            }
        }

        static void Palette()
        {
            List<CommandEntry> all = new List<CommandEntry>();
            foreach (string[] e in new string[][] {
                new string[] { CleanUpTexts.CleanUp, CleanUpTexts.CleanUpWords },
                new string[] { CleanUpTexts.Hide, CleanUpTexts.HideWords },
                new string[] { CleanUpTexts.Hidden, CleanUpTexts.HiddenWords },
                new string[] { "Keep data", "retention keep days delete lifecycle rule" } })
            {
                CommandEntry c = new CommandEntry();
                c.Group = CommandGroups.Pages;
                c.Title = e[0];
                c.Keywords = e[1];
                all.Add(c);
            }
            T.Eq(CleanUpTexts.CleanUp, CommandSearch.Search("clean up", all, 5)[0].Title, "Ctrl+K finds Clean up devices for 'clean up'");
            T.Eq(CleanUpTexts.CleanUp, CommandSearch.Search("clean", all, 5)[0].Title, "and for 'clean'");
            T.Eq(CleanUpTexts.Hide, CommandSearch.Search("hide", all, 5)[0].Title, "and Hide from the dashboard for 'hide'");
            T.Check(CommandSearch.Search("delete test", all, 5).Exists(delegate (CommandEntry c) { return c.Title == CleanUpTexts.CleanUp; }), "'delete test' finds Clean up devices");
            T.Check(CleanUpTexts.CleanUp == "Clean up devices" && CleanUpTexts.Hide == "Hide from the dashboard" && CleanUpTexts.ShowAgain == "Show again", "the names follow the word list");
        }

        static void Texts()
        {
            string[] files = { "src/CleanUp.cs", "src/HiddenDevices.cs", "src/Ui.CleanUp.cs" };
            foreach (string f in files)
            {
                string path = File.Exists(f) ? f : Path.Combine("..", f);
                if (!File.Exists(path)) continue;
                string text = File.ReadAllText(path);
                T.Check(text.IndexOf("Add customer", StringComparison.Ordinal) < 0, f + " has no Add customer");
                T.Check(text.IndexOf("New agent links", StringComparison.Ordinal) < 0 && text.IndexOf("\"New links", StringComparison.Ordinal) < 0, f + " has no old link names");
                T.Check(text.IndexOf("Mansoft", StringComparison.OrdinalIgnoreCase) < 0 && text.IndexOf("Lundbeck", StringComparison.OrdinalIgnoreCase) < 0, f + " has no real customer name");
                T.Check(!System.Text.RegularExpressions.Regex.IsMatch(text, "\"[^\"]*[^.\\\\/]\\.\\.[^./][^\"]*\""), f + " has no double full stop in a text");
            }
            CleanUpPlan p = new CleanUpPlan();
            T.Check(CleanText.Refused(CleanTarget.CustomerStorage("stcontosotv01"), new CleanStoreException("x", 403, "")).EndsWith("."), "the refusal text ends with a full stop");
            T.Check(p.Summary() == "Nothing.", "an empty plan says nothing is found");
        }
    }
}
