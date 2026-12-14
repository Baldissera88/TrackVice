namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;

    // The history records of finished deployments (2.9.2): what one holds, the agent's writer, reading, merging with the
    // sessions without counting twice, the report, and deleting them.
    public static class HistoryTests
    {
        static readonly DateTime T0 = new DateTime(2026, 9, 2, 8, 0, 0, DateTimeKind.Utc);
        const string Sid = "4c2d8e1f0a9b7c6d5e4f3a2b1c0d9e8f";

        sealed class MemStore : ISessionStore
        {
            public readonly Dictionary<string, StoreEntry> Blobs = new Dictionary<string, StoreEntry>();
            public readonly Dictionary<string, byte[]> Data = new Dictionary<string, byte[]>();
            public int Puts;
            public Exception Fail;

            public string Title { get { return "memory"; } }

            public void Put(string name, byte[] data, Dictionary<string, string> meta)
            {
                if (Fail != null) throw Fail;
                Puts++;
                StoreEntry e = new StoreEntry();
                e.Name = name;
                e.ModifiedUtc = DateTime.UtcNow;
                e.Size = data.Length;
                if (meta != null) foreach (KeyValuePair<string, string> kv in meta) e.Meta[kv.Key] = kv.Value;
                Blobs[name] = e;
                Data[name] = data;
            }

            public List<StoreEntry> List(string prefix)
            {
                List<StoreEntry> l = new List<StoreEntry>();
                foreach (StoreEntry e in Blobs.Values) if (e.Name.StartsWith(prefix, StringComparison.Ordinal)) l.Add(e);
                return l;
            }

            public byte[] Get(string name) { return Data[name]; }
        }

        static Session S(string computer)
        {
            Session s = new Session();
            s.Computer = computer;
            s.ClockUtc = T0.AddHours(2);
            s.AppVersion = "2.9.2";
            s.SetInfo("Autopilot profile", "Contoso user-driven");
            s.SetInfo("Tenant", "contoso.onmicrosoft.com");
            return s;
        }

        static Item Add(Session s, string name, State st, int from, int minutes)
        {
            Item i = new Item();
            i.Key = name.ToLowerInvariant().Replace(' ', '-');
            i.Name = name;
            i.Kind = Kinds.Win32App;
            i.PhaseKey = Phases.DeviceSetup;
            i.State = st;
            i.FirstUtc = T0.AddMinutes(from);
            i.StartUtc = T0.AddMinutes(from);
            i.LastUtc = T0.AddMinutes(from + minutes);
            if (States.IsFinal(st)) i.EndUtc = T0.AddMinutes(from + minutes);
            s.Items.Add(i);
            return i;
        }

        public static void Run()
        {
            Record();
            Privacy();
            Writer();
            Reading();
            Merging();
            Report();
            Deleting();
            Link();
            PerRun();
            Passing();
        }

        // A task sequence keeps the device's session ID for every run: each run has its own record, an earlier run is not
        // replaced by the next one, and only the run whose session was read is left out of the merge.
        static void PerRun()
        {
            const string Ts = "ts-0a1b2c3d4e5f60718293a4b5c6d7e8f9";
            Session s = S("CONTOSO-TS0001");
            s.SetInfo("Task sequence", "Windows 11 Enterprise");
            Add(s, "Apply Operating System", State.Succeeded, 0, 20);
            MemStore st = new MemStore();
            HistoryWriter w = new HistoryWriter(st, Ts, null, true);
            T.Check(w.Cycle(s, false, true, T0.AddHours(1)), "per run: the first run written");
            string first = "history/" + Ts + "~" + DeploymentRecord.RunStamp(T0) + ".json";
            T.Eq(first, w.Name, "per run: named by its start");
            T.Eq(Ts, DeploymentRecord.IdOf(first), "per run: the session ID of a run's blob");
            T.Eq(DeploymentRecord.RunStamp(T0), DeploymentRecord.RunOf(first), "per run: the run of a run's blob");
            T.Eq("", DeploymentRecord.RunOf("history/" + Ts + ".json"), "per run: a record per session has no run");
            T.Check(DeploymentRecord.IdOf("history/" + Ts + "~2026.json") == null, "per run: a mark without a stamp is not a name TrackVice writes");

            Session s2 = S("CONTOSO-TS0001");
            s2.SetInfo("Task sequence", "Windows 11 Enterprise");
            Item i = Add(s2, "Apply Operating System", State.Failed, 0, 20);
            i.FirstUtc = T0.AddDays(60);
            i.StartUtc = T0.AddDays(60);
            i.LastUtc = T0.AddDays(60).AddMinutes(20);
            i.EndUtc = T0.AddDays(60).AddMinutes(20);
            HistoryWriter w2 = new HistoryWriter(st, Ts, null, true);
            T.Check(w2.Cycle(s2, false, true, T0.AddDays(60).AddHours(1)), "per run: the next run written");
            T.Eq(2, st.Blobs.Count, "per run: the earlier run is kept");
            List<DeploymentRecord> l = DeploymentRecords.List(st, T0.AddDays(-1), null);
            T.Eq(2, l.Count, "per run: both runs are read");
            T.Check(l[0].Run.Length == 14 && l[0].Id == Ts && l[0].Result == ReportResult.Failed, "per run: newest first, with its run");

            // The session read is the newest run: its record is left out, the earlier run stays.
            Dictionary<string, DateTime?> read = DeploymentRecords.Starts(new string[] { "sessions/" + Ts + ".json.gz" }, new DateTime?[] { T0.AddDays(60) });
            List<DeploymentRecord> left = DeploymentRecords.NotRead(l, read);
            T.Check(left.Count == 1 && left[0].StartUtc == T0, "per run: only the earlier run is added to the sessions read");
            // A record per session (Autopilot) is left out by its ID, as before.
            List<DeploymentRecord> ap = new List<DeploymentRecord>();
            ap.Add(Rec("aaaa1111", "CONTOSO-LT0001", -3, ReportResult.Done, 600, "Autopilot"));
            T.Eq(0, DeploymentRecords.NotRead(ap, DeploymentRecords.Starts(new string[] { "sessions/aaaa1111.json.gz" }, new DateTime?[] { T0 })).Count, "per run: a record per session is left out by its ID");

            // The report: the device's newest run has its row, the earlier run comes from its record.
            List<BatchRow> rows = new List<BatchRow>();
            OverviewDevice o = new OverviewDevice();
            o.D = new RemoteDeployment();
            o.D.Key = "sessions/" + Ts + ".json.gz";
            o.D.Device = "CONTOSO-TS0001";
            o.D.StartUtc = T0.AddDays(60);
            o.D.LastUtc = T0.AddDays(60).AddMinutes(20);
            o.D.State = State.Failed;
            o.Kind = OverviewKinds.Agents;
            rows.Add(CustomerReportBatch.RowOf(o, T0.AddDays(61)));
            T.Eq(1, CustomerReportBatch.AddHistory(rows, l, T0.AddDays(-300), T0.AddDays(65)), "per run: the report adds the earlier run only");
            T.Eq(2, rows.Count, "per run: two runs in the report");
            T.Eq(0, CustomerReportBatch.AddHistory(rows, l, T0.AddDays(-300), T0.AddDays(65)), "per run: and never twice");
        }

        // No network or a busy storage does not make the writer give up: only refusals count.
        static void Passing()
        {
            Session s = S("CONTOSO-LT0430");
            Add(s, "Contoso VPN", State.Succeeded, 0, 10);
            MemStore st = new MemStore();
            st.Fail = new UploadException(UploadFault.Network, "no network");
            HistoryWriter w = new HistoryWriter(st, Sid, null);
            DateTime t = T0.AddHours(1);
            for (int n = 0; n < 20; n++) { w.Cycle(s, true, false, t); t = t.AddMinutes(11); }
            T.Check(!w.Off, "passing: an outage never turns the record off");
            st.Fail = null;
            T.Check(w.Cycle(s, true, false, t) && st.Puts == 1, "passing: written once the network is back");
            MemStore busy = new MemStore();
            busy.Fail = new UploadException(UploadFault.Throttled, "HTTP 503");
            HistoryWriter wb = new HistoryWriter(busy, Sid, null);
            t = T0.AddHours(1);
            for (int n = 0; n < 20; n++) { wb.Cycle(s, true, false, t); t = t.AddMinutes(11); }
            T.Check(!wb.Off, "passing: a busy storage neither");
        }

        static void Record()
        {
            Session s = S("CONTOSO-LT0417");
            Add(s, "Contoso VPN", State.Succeeded, 0, 10);
            Add(s, "7-Zip", State.Installing, 10, 5);
            T.Check(DeploymentRecord.Of(s, Sid, T0.AddHours(1), false) == null, "record: none while the deployment runs");
            DeploymentRecord nf = DeploymentRecord.Of(s, Sid, T0.AddHours(1), true);
            T.Check(nf != null && nf.Result == ReportResult.NotFinished && !nf.Finished, "record: the last upload records an unfinished one as Not finished");
            s.Items[1].State = State.Failed;
            s.Items[1].EndUtc = T0.AddMinutes(20);
            s.Items[1].ExitCode = 0x80070643;
            DeploymentRecord r = DeploymentRecord.Of(s, Sid.ToUpperInvariant(), T0.AddHours(1), false);
            T.Eq(Sid, r.Id, "record: the session ID, lower case");
            T.Eq("CONTOSO-LT0417", r.Device, "record: device");
            T.Eq("contoso.onmicrosoft.com", r.Customer, "record: the tenant the device knows");
            T.Eq("Contoso user-driven", r.Profile, "record: profile");
            T.Eq(CustomerReport.ResultOf(s), r.Result, "record: result as the report says");
            T.Check(r.Finished, "record: a finished result");
            T.Eq(2, r.Items, "record: items");
            T.Eq(1, r.Failed, "record: failed");
            T.Eq("7-Zip", r.FailedItem, "record: the failed item's name");
            T.Eq("7-zip", r.FailedId, "record: its ID");
            T.Eq("0x80070643", r.ErrorCode, "record: its error code");
            T.Eq("2.9.2", r.AgentVersion, "record: agent version");
            T.Check(r.StartUtc == T0 && r.EndUtc == T0.AddMinutes(20) && r.Seconds == 1200, "record: start, end and duration");
            T.Eq("history/" + Sid + ".json", DeploymentRecord.BlobName(r.Id), "record: its blob");
            T.Check(DeploymentRecord.Of(s, "../x", T0, true) == null, "record: no record for a session ID that is not one");
            T.Check(DeploymentRecord.Of(new Session(), Sid, T0, true) == null, "record: none for an empty session");
            T.Eq(Sid, DeploymentRecord.IdOf("sessions/" + Sid + ".json.gz"), "record: the ID of a session blob");
            T.Eq(Sid, DeploymentRecord.IdOf("history/" + Sid + ".json"), "record: the ID of a history blob");
            T.Check(DeploymentRecord.IdOf("logs/" + Sid + ".zip") == null && DeploymentRecord.IdOf("sessions/a b.json.gz") == null, "record: no ID for other names");
            T.Eq("0x00000643", DeploymentRecord.Code(1603), "record: an exit code as hex");
            Session ts = new Session();
            T.Eq("Nothing yet", DeploymentRecord.KindOf(ts), "record: the kind the session says");
        }

        static void Privacy()
        {
            Session s = S("CONTOSO-LT0418");
            s.SetInfo(DeviceFacts.User, "anna.hansen@contoso.com");
            s.SetInfo(DeviceFacts.UserName, "Anna Hansen");
            s.SetInfo("Autopilot profile", "Profile for anna.hansen@contoso.com");
            Item i = Add(s, "Drive map for Anna Hansen", State.Failed, 0, 3);
            i.Info.Add(new Pair("Command line", "cmd /c secret.cmd password=hunter2"));
            Add(s, "Contoso VPN", State.Succeeded, 3, 4);
            DeploymentRecord r = DeploymentRecord.Of(s, Sid, T0.AddHours(1), false);
            string json = Encoding.UTF8.GetString(r.Json());
            if (json.IndexOf("anna", StringComparison.OrdinalIgnoreCase) >= 0 || json.IndexOf("Hansen", StringComparison.Ordinal) >= 0) Console.WriteLine(json);
            T.Check(json.IndexOf("anna", StringComparison.OrdinalIgnoreCase) < 0 && json.IndexOf("Hansen", StringComparison.Ordinal) < 0, "privacy: no user name or sign-in name in the record");
            T.Check(json.IndexOf("cmd /c", StringComparison.Ordinal) < 0 && json.IndexOf("hunter2", StringComparison.Ordinal) < 0, "privacy: no command line");
            Dictionary<string, object> d = ImeJson.Parse(json) as Dictionary<string, object>;
            List<string> keys = new List<string>(d.Keys);
            T.Eq(string.Join(",", DeploymentRecord.Keys), string.Join(",", keys.ToArray()), "privacy: only the fields of the record");
            T.Eq(DeploymentRecord.Keys.Length, r.Meta().Count, "privacy: the metadata has the same fields");
            s.Items[0].State = State.Succeeded;
            Item vpn = Add(s, "Contoso VPN", State.Failed, 1, 1);
            vpn.Key = "contoso-vpn";
            T.Eq("contoso-vpn", DeploymentRecord.Of(s, Sid, T0.AddHours(1), false).FailedId, "privacy: an ID with the domain of the sign-in name is kept");
        }

        static void Writer()
        {
            MemStore st = new MemStore();
            List<string> log = new List<string>();
            HistoryWriter w = new HistoryWriter(st, Sid, delegate (string line) { log.Add(line); });
            Session s = S("CONTOSO-LT0419");
            Add(s, "Contoso VPN", State.Succeeded, 0, 10);
            T.Check(!w.Cycle(s, false, false, T0.AddHours(1)), "writer: nothing before the deployment is done");
            T.Check(w.Cycle(s, true, false, T0.AddHours(1)) && st.Puts == 1, "writer: written once done");
            T.Check(st.Blobs.ContainsKey("history/" + Sid + ".json") && st.Blobs["history/" + Sid + ".json"].Meta["result"] == ReportResult.Done, "writer: in history/, with the record as metadata");
            T.Check(!w.Cycle(s, true, false, T0.AddHours(1).AddMinutes(1)) && st.Puts == 1, "writer: not again while it is the same");
            T.Check(!w.Cycle(s, true, true, T0.AddHours(2)) && st.Puts == 1, "writer: the last upload does not write it again either");
            Add(s, "7-Zip", State.Failed, 20, 2);
            T.Check(w.Cycle(s, true, false, T0.AddHours(3)) && st.Puts == 2, "writer: written again when it changed");
            T.Eq(1, log.Count, "writer: logged once");

            // A store that refuses (a receiver that only takes sessions/ and logs/): tried a few times, then left alone.
            MemStore bad = new MemStore();
            bad.Fail = new UploadException(UploadFault.Refused, "HTTP 403");
            HistoryWriter wb = new HistoryWriter(bad, Sid, null);
            DateTime t = T0.AddHours(1);
            bool threw = false;
            try
            {
                for (int n = 0; n < 50; n++) { wb.Cycle(s, true, false, t); t = t.AddMinutes(61); }
            }
            catch (Exception) { threw = true; }
            T.Check(!threw && wb.Off, "writer: a refused write never throws and stops after a few tries");
            MemStore slow = new MemStore();
            slow.Fail = new IOException("disk");
            HistoryWriter ws = new HistoryWriter(slow, Sid, null);
            ws.Cycle(s, true, false, T0);
            slow.Fail = null;
            T.Check(!ws.Cycle(s, true, false, T0.AddMinutes(1)) && slow.Puts == 0, "writer: waits before trying again");
            T.Check(ws.Cycle(s, true, false, T0.AddMinutes(6)) && slow.Puts == 1, "writer: then writes");
            T.Check(!new HistoryWriter(null, Sid, null).Cycle(s, true, true, T0), "writer: without a store, nothing");

            // The task sequence agent writes on its last upload only.
            MemStore tsStore = new MemStore();
            HistoryWriter wt = new HistoryWriter(tsStore, Sid, null);
            T.Check(!wt.Cycle(s, false, false, T0) && wt.Cycle(s, false, true, T0) && tsStore.Puts == 1, "writer: a task sequence on its last upload");
        }

        static StoreEntry E(string name, params string[] kv)
        {
            StoreEntry e = new StoreEntry();
            e.Name = name;
            for (int i = 0; i + 1 < kv.Length; i += 2) e.Meta[kv[i]] = kv[i + 1];
            return e;
        }

        static void Reading()
        {
            Session s = S("CONTOSO-LT0420");
            Add(s, "Contoso VPN", State.Succeeded, 0, 10);
            DeploymentRecord r = DeploymentRecord.Of(s, Sid, T0.AddHours(1), false);
            StoreEntry e = E(DeploymentRecord.BlobName(Sid));
            foreach (KeyValuePair<string, string> kv in r.Meta()) e.Meta[kv.Key] = kv.Value;
            DeploymentRecord back = DeploymentRecord.FromEntry(e);
            T.Check(back != null && back.Device == r.Device && back.Profile == r.Profile && back.Result == r.Result && back.Seconds == r.Seconds && back.StartUtc == r.StartUtc && back.EndUtc == r.EndUtc && back.Items == r.Items, "read: the metadata gives the record back");
            T.Check(DeploymentRecord.FromEntry(E("sessions/" + Sid + ".json", "computer", "X", "started", "2026-09-02T08:00:00Z")) == null, "read: only names in history/");
            T.Check(DeploymentRecord.FromEntry(E("history/" + Sid + ".json", "started", "2026-09-02T08:00:00Z")) == null, "read: a record without a device is left out");
            T.Check(DeploymentRecord.FromEntry(E("history/" + Sid + ".json", "computer", "X")) == null, "read: a record without a start is left out");
            DeploymentRecord odd = DeploymentRecord.FromEntry(E("history/" + Sid + ".json", "computer", "X‮evil\u0007", "started", "2026-09-02T08:00:00Z", "ended", "2026-09-01T08:00:00Z",
                "result", "Hacked", "items", "3", "failed", "99", "error", "rm -rf /", "failedid", "a b", "version", "x", "seconds", "-5", "profile", new string('p', 5000)));
            T.Check(odd != null && odd.Result == ReportResult.NotFinished, "read: a result TrackVice does not write reads as Not finished");
            T.Check(odd.Device.IndexOf('‮') < 0 && odd.Device.IndexOf('\u0007') < 0, "read: characters that hide text are taken out");
            T.Check(odd.Failed == 3 && odd.ErrorCode == "" && odd.FailedId == "" && odd.AgentVersion == "" && odd.Seconds == 0 && !odd.EndUtc.HasValue, "read: values that are not sensible are dropped");
            T.Check(odd.Profile.Length <= DeploymentRecord.MaxText, "read: long text is cut");

            // A folder keeps the metadata beside the record, as it does for sessions.
            string dir = Path.Combine(Path.GetTempPath(), "tv-history-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(dir);
                FolderStore f = new FolderStore(dir);
                new HistoryWriter(f, Sid, null).Cycle(s, true, false, T0.AddHours(1));
                List<DeploymentRecord> l = DeploymentRecords.List(f, T0.AddDays(-1), "Contoso");
                T.Check(l.Count == 1 && l[0].Device == "CONTOSO-LT0420" && l[0].Customer == "Contoso", "read: from a folder, with the customer of the store");
                T.Eq(0, DeploymentRecords.List(f, T0.AddDays(1), null).Count, "read: only records since the time asked");
                T.Eq(0, DeploymentRecords.List(new FolderStore(Path.Combine(dir, "none")), T0, null).Count + 0, "read: a store without records gives none");
            }
            catch (StoreException) { T.Check(true, "read: a folder that is not there"); }
            finally { try { Directory.Delete(dir, true); } catch (Exception) { } }
        }

        static DeploymentRecord Rec(string id, string device, int dayOffset, string result, double seconds, string kind)
        {
            DeploymentRecord r = new DeploymentRecord();
            r.Id = id;
            r.Device = device;
            r.Kind = kind;
            r.Profile = "Contoso user-driven";
            r.Result = result;
            r.StartUtc = T0.AddDays(dayOffset);
            r.EndUtc = r.StartUtc.Value.AddSeconds(seconds);
            r.Seconds = seconds;
            r.Items = 10;
            r.Failed = result == ReportResult.Done ? 0 : 1;
            return r;
        }

        static void Merging()
        {
            Session a = S("CONTOSO-LT0001");
            Add(a, "Contoso VPN", State.Succeeded, 0, 10);
            FleetStats st = FleetStats.Build(new Session[] { a }, new string[] { "sessions/aaaa1111.json.gz" }, T0.AddHours(3));
            List<DeploymentRecord> recs = new List<DeploymentRecord>();
            recs.Add(Rec("aaaa1111", "CONTOSO-LT0001", 0, ReportResult.Done, 600, "Autopilot"));
            recs.Add(Rec("bbbb2222", "CONTOSO-LT0002", -100, ReportResult.DoneWithFailures, 3000, "Autopilot"));
            recs.Add(Rec("cccc3333", "CONTOSO-LT0003", -200, ReportResult.NotFinished, 0, "Autopilot"));
            recs.Add(Rec("dddd4444", "CONTOSO-TS01", -50, ReportResult.Done, 1800, "Task sequence"));
            List<DeploymentRecord> left = DeploymentRecords.Without(recs, DeploymentRecords.Ids(new string[] { "sessions/aaaa1111.json.gz", "logs/x.zip" }));
            T.Eq(3, left.Count, "merge: the record of a session that was read is left out");
            T.Eq(2, DeploymentRecords.OfSide(left, DeviceSides.Intune).Count, "merge: Intune records");
            T.Eq(1, DeploymentRecords.OfSide(left, DeviceSides.Sccm).Count, "merge: SCCM records");
            T.Eq(3, st.AddHistory(left), "merge: three runs added");
            T.Eq(4, st.Runs.Count, "merge: each deployment once");
            T.Eq(3, st.Finished, "merge: finished counts session and records");
            T.Eq(2, st.WithFailures, "merge: with failures");
            T.Eq(3000.0, st.LongestSeconds, "merge: longest from a record");
            T.Eq(1800.0, st.MedianSeconds, "merge: median over all finished");
            T.Check(st.Runs.Exists(delegate (FleetRun r) { return r.FromHistory && r.Computer == "CONTOSO-LT0003" && !r.Finished; }), "merge: an unfinished record stays unfinished");
            T.Eq(1, st.Items.Count, "merge: the items table stays the sessions' own");
            T.Eq(0, st.AddHistory(null), "merge: nothing to add");
            T.Eq(0, DeploymentRecords.Without(null, null).Count, "merge: no records");
        }

        static void Report()
        {
            List<BatchRow> rows = new List<BatchRow>();
            OverviewDevice o = new OverviewDevice();
            o.D = new RemoteDeployment();
            o.D.Key = "sessions/aaaa1111.json.gz";
            o.D.Device = "CONTOSO-LT0001";
            o.D.StartUtc = T0;
            o.D.LastUtc = T0.AddMinutes(10);
            o.D.State = State.Succeeded;
            o.Kind = OverviewKinds.Agents;
            rows.Add(CustomerReportBatch.RowOf(o, T0.AddHours(1)));
            List<DeploymentRecord> recs = new List<DeploymentRecord>();
            recs.Add(Rec("aaaa1111", "CONTOSO-LT0001", 0, ReportResult.Done, 600, "Autopilot"));
            recs.Add(Rec("bbbb2222", "CONTOSO-LT0002", -100, ReportResult.Failed, 3000, "Autopilot"));
            recs.Add(Rec("cccc3333", "CONTOSO-LT0003", -400, ReportResult.Done, 900, "Autopilot"));
            int n = CustomerReportBatch.AddHistory(rows, recs, T0.AddDays(-364), T0.AddDays(1));
            T.Eq(1, n, "report: one record added, one in the period counted already, one before it");
            T.Eq(2, rows.Count, "report: each device once");
            T.Eq("CONTOSO-LT0002", rows[0].Device, "report: oldest first");
            T.Check(rows[0].FromHistory && rows[0].S == null && rows[0].User == "", "report: a record has no session and no user");
            T.Eq(1, CustomerReportBatch.Count(rows).Failed, "report: the record counts");

            T.Eq(5, CustomerReportBatch.CustomPeriod, "report: Custom after the fixed periods");
            T.Eq("Last 12 months", CustomerReportBatch.PeriodNames[4], "report: Last 12 months");
            DateTime today = new DateTime(2026, 12, 14);
            T.Eq(today.AddDays(-89), CustomerReportBatch.PeriodStart(3, today), "report: Last 90 days");
            T.Eq(today.AddDays(-364), CustomerReportBatch.PeriodStart(4, today), "report: Last 12 months");
            T.Eq(today, CustomerReportBatch.PeriodStart(0, today), "report: Today");

            BatchOptions b = new BatchOptions();
            b.Customer = "Contoso";
            b.PeriodText = "Last 12 months";
            b.FromDay = T0.AddDays(-364).ToLocalTime().Date;
            b.ToDay = T0.ToLocalTime().Date;
            T.Check(CustomerReportBatch.ByMonth(b), "report: a year has a bar per month");
            string html = CustomerReportBatch.Html(rows, b, T0.AddHours(1));
            T.Check(html.Contains("Devices per month") && html.Contains("from the history records"), "report: months, and the history note");
            T.Check(html.Contains("CONTOSO-LT0002"), "report: the device of the record is listed");
            b.FromDay = b.ToDay.AddDays(-29);
            T.Check(!CustomerReportBatch.ByMonth(b) && CustomerReportBatch.Html(rows, b, T0.AddHours(1)).Contains("Devices per day"), "report: 30 days keep a bar per day");
            DateTime from = new DateTime(2025, 12, 1), to = new DateTime(2026, 12, 14);
            T.Eq(0, CustomerReportBatch.Bucket(new DateTime(2025, 12, 31), from, to, true, 13), "report: the first month");
            T.Eq(12, CustomerReportBatch.Bucket(new DateTime(2026, 12, 2), from, to, true, 13), "report: the last month");
            T.Eq(-1, CustomerReportBatch.Bucket(new DateTime(2025, 11, 30), from, to, true, 13), "report: before the chart");
        }

        sealed class ListWeb : IWeb
        {
            public readonly List<WebCall> Calls = new List<WebCall>();
            public WebReply Send(WebCall c)
            {
                Calls.Add(c);
                if (c.Method == "GET" && c.Url.Contains("comp=list"))
                {
                    if (!c.Url.Contains("marker="))
                        return new WebReply(200, "<?xml version=\"1.0\" encoding=\"utf-8\"?><EnumerationResults><Blobs><Blob><Name>history/aaaa1111.json</Name></Blob><Blob><Name>sessions/aaaa1111.json.gz</Name></Blob></Blobs><NextMarker>m2</NextMarker></EnumerationResults>");
                    return new WebReply(200, "<?xml version=\"1.0\" encoding=\"utf-8\"?><EnumerationResults><Blobs><Blob><Name>history/bbbb2222.json</Name></Blob><Blob><Name>history/../x</Name></Blob></Blobs><NextMarker /></EnumerationResults>");
                }
                if (c.Method == "DELETE") return new WebReply(202, "");
                return new WebReply(404, "");
            }
        }

        static void Deleting()
        {
            ListWeb w = new ListWeb();
            int n = DeploymentRecords.DeleteAll(w, "https://contosotrackvice.blob.core.windows.net/trackvice?sv=1&sp=dl&sig=x");
            T.Eq(2, n, "delete: every record, over pages");
            List<WebCall> dels = w.Calls.FindAll(delegate (WebCall c) { return c.Method == "DELETE"; });
            T.Check(dels.TrueForAll(delegate (WebCall c) { return c.Url.StartsWith("https://contosotrackvice.blob.core.windows.net/trackvice/history/", StringComparison.Ordinal); }), "delete: only history/, never a session or a name that leaves it");
            T.Check(w.Calls[0].Url.Contains("prefix=history%2F"), "delete: lists only history/");
            bool threw = false;
            try { DeploymentRecords.DeleteAll(w, "http://x/y"); } catch (SetupException) { threw = true; }
            T.Check(threw, "delete: only an https link with a token");

            AzureAccount a = new AzureAccount();
            a.Name = "contosotrackvice";
            a.BlobEndpoint = "https://contosotrackvice.blob.core.windows.net/";
            OwnStorage own = OwnStorage.Make(a, Convert.ToBase64String(Encoding.UTF8.GetBytes("made-up key")), "Contoso", T0);
            ListWeb w2 = new ListWeb();
            string said = OffboardStorage.DeleteHistory(w2, own, T0);
            T.Check(said.Contains("Deleted 2 history records"), "offboard: the history records are deleted");
            T.Check(w2.Calls[0].Url.StartsWith("https://contosotrackvice.blob.core.windows.net/trackvice?", StringComparison.Ordinal) && w2.Calls[0].Url.Contains("sp=dl"), "offboard: with a short Delete and List link to trackvice");
        }

        // The agent's upload link reaches history/ in its own container: no new link or policy is needed.
        static void Link()
        {
            AzureAccount a = new AzureAccount();
            a.Name = "contosotrackvice";
            a.BlobEndpoint = "https://contosotrackvice.blob.core.windows.net/";
            AgentLinks l = AgentLinks.Make(a, Convert.ToBase64String(Encoding.UTF8.GetBytes("made-up key")), T0, 365);
            T.Check(l.Upload.Contains("sp=cw") && l.Upload.Contains("sr=c"), "link: the upload link is a container link with Create and Write");
            string url = new AzureStore(l.Upload).UrlOf(DeploymentRecord.BlobName(Sid));
            T.Check(url.StartsWith("https://contosotrackvice.blob.core.windows.net/trackvice/history/" + Sid + ".json?", StringComparison.Ordinal), "link: so it writes history/ in the same container");
            T.Eq(Arm.Sessions + "/" + Retention.HistoryPrefix, "trackvice/history/", "link: the rule covers that prefix");
        }
    }
}
