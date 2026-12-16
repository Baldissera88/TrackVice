namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Text;

    // 3.0.1: the packages together. What the readers write is what the rules read, the verdicts reach Overview, the live
    // view page and the wording, and a refused link says it may have been renewed elsewhere. Made-up data.
    public static class V301IntegrationTests
    {
        static readonly DateTime Now = new DateTime(2026, 12, 16, 9, 30, 0, DateTimeKind.Utc);
        const string Zero = "00000000-0000-0000-0000-000000000000";
        const string User = "5d1c7b2e-3a4f-4b6c-9d8e-7f6a5b4c3d2e";

        public static void Run()
        {
            RegistryResultFormat();
            FailDetailsFormat();
            StaleDetails();
            DetectedState();
            RestartChip();
            OverviewReconciles();
            OverviewRotationHint();
            RotationMatch();
            LiveChip();
            RestartStillOpen();
            EspLagReloaded();
        }

        // A 3.0.1 agent uploads the item as done (W1); the app, after loading it, still says the ESP was behind.
        static void EspLagReloaded()
        {
            Item i = Win32("win32:contoso-agent");
            Ev(i, "IME registry", 10, State.Succeeded, "IME registry: installed");
            Ev(i, "ESP", 20, State.Installing, "ESP: in progress");
            Session s = V301ScriptTests.Sess(Modes.Agent, i);
            Finder.Run(s, V301Data.T0.AddMinutes(30), true);
            T.Eq(State.Succeeded, i.State, "esp lag: done on the agent");
            Session loaded = Session.FromJson(s.ToJson());
            Finder.Run(loaded, V301Data.T0.AddMinutes(31), true);
            Item j = loaded.Find(i.Key);
            T.Check(j != null && j.State == State.Succeeded && j.Verdict != null && j.Verdict.Code == VerdictCodes.DoneEspLag, "esp lag: the app says so after loading the upload");
            T.Eq("Win32 app \u00b7 finished: success \u00b7 ESP behind", WatchHead.Sub(j, Now), "esp lag: the sub line");
            // A plain success with no ESP row after it gets no verdict.
            Item k = Win32("win32:contoso-tools");
            Ev(k, "ESP", 5, State.Installing, "ESP: in progress");
            Ev(k, "IME registry", 10, State.Succeeded, "IME registry: installed");
            k.State = State.Succeeded;
            T.Check(Reconciler.For(V301ScriptTests.Sess(Modes.Agent, k), k, Now) == null, "esp lag: none when the ESP is not behind");
        }

        // A restart asked for minutes ago, with news a minute later, is not over yet: the device may still go down.
        static void RestartStillOpen()
        {
            DateTime at = Now.AddMinutes(-6);
            Item r = new Item();
            r.Key = "restart:1";
            r.Name = "Restart";
            r.Kind = Kinds.Restart;
            r.PhaseKey = Phases.Restarts;
            r.StartUtc = at;
            r.FirstUtc = r.LastUtc = at;
            r.State = State.Installing;
            Item o = Win32("win32:contoso-agent");
            Ev(o, "IntuneManagementExtension", 0, State.Installing, "Install started");
            o.Events[0].TimeUtc = at.AddMinutes(2);
            Session s = V301ScriptTests.Sess(Modes.Intune, r, o);
            Finder.Run(s, Now, true);
            T.Eq(State.Installing, r.State, "restart: still open a few minutes after the request");
            o.Events[0].TimeUtc = at.AddMinutes(20);
            Finder.Run(s, at.AddMinutes(25), true);
            T.Eq(State.Succeeded, r.State, "restart: over once the device worked on for a while");
            T.Eq(1, OffTime.Spans(s).Count, "restart: its time off is still counted");
            Finder.Run(s, at.AddMinutes(25), true);
            T.Eq(State.Succeeded, r.State, "restart: the same on a second run");
        }

        static Session Build(List<Obs> list)
        {
            Session s = new Session();
            new Tracker(s).ApplyAll(list);
            return s;
        }

        static LogLine L(string text, DateTime utc, int n)
        {
            LogLine l = new LogLine();
            l.Text = text;
            l.Raw = text;
            l.Utc = utc;
            l.File = "ime.log";
            l.LineNo = n;
            l.Thread = "7";
            return l;
        }

        // The registry results of both contexts, as the reader writes them, decide S2 with the error code in them.
        static void RegistryResultFormat()
        {
            string id = V301Data.ScriptId;
            foreach (int code in new int[] { 0, 5 })
            {
                MemoryRegistry r = new MemoryRegistry();
                r.Sz(MdmWatch.Scripts + "\\" + Zero + "\\" + id, "Result", "Success");
                r.Dword(MdmWatch.Scripts + "\\" + Zero + "\\" + id, "ErrorCode", 0);
                r.Sz(MdmWatch.Scripts + "\\" + Zero + "\\" + id, "LastUpdatedTimeUtc", "12/15/2026 22:00:03");
                r.Sz(MdmWatch.Scripts + "\\" + User + "\\" + id, "Result", "Failed");
                r.Dword(MdmWatch.Scripts + "\\" + User + "\\" + id, "ErrorCode", code);
                r.Sz(MdmWatch.Scripts + "\\" + User + "\\" + id, "LastUpdatedTimeUtc", "12/15/2026 22:05:19");
                Session s = Build(new MdmWatch().Read(r, Now));
                Item it = s.Find(MdmWatch.ScriptKey(id));
                T.Check(it != null, "formats: the script item is there");
                if (it == null) return;
                ScriptResult u = ScriptResult.Parse(it.Get(InfoKeys.ScriptResultAsUser));
                T.Check(u != null && !u.Success && u.ErrorCode == code && u.TimeUtc.HasValue, "formats: the reader's text gives the error code " + code + ": " + it.Get(InfoKeys.ScriptResultAsUser));
                it.Attempts.Clear();
                Verdict v = Reconciler.For(s, it, Now);
                if (code == 0) T.Check(v != null && v.Code == VerdictCodes.DoneWithNote, "formats: device success, user failed with 0 is done with a note");
                else T.Check(v == null || v.Code != VerdictCodes.DoneWithNote, "formats: a user run that failed with 5 is never done with a note");
            }
            ScriptResult plain = ScriptResult.Parse("Failed, 5, 2026-12-15T22:05:19Z");
            T.Check(plain != null && plain.ErrorCode == 5, "formats: a plain number is read too");
        }

        static List<Obs> Ime(params string[] lines)
        {
            ImeLogParser p = new ImeLogParser("IntuneManagementExtension");
            List<Obs> o = new List<Obs>();
            int n = 0;
            foreach (string s in lines) p.Read(L(s, V301Data.T0.AddSeconds(n), ++n), o);
            return o;
        }

        // A signature failure read from the log reaches S5 with its message.
        static void FailDetailsFormat()
        {
            string a = V301Data.ScriptId;
            string bad = "[PowerShell] Fail, the details are {\"SigningCode\":1,\"SigningMsg\":\"(Failure) the certificate is not trusted\",\"EncryptionMsg\":\"(Success)\",\"ErrorCode\":0}";
            Session s = Build(Ime("[PowerShell] Processing policy with id = " + a + " for user " + Zero,
                "[PowerShell] User Id = " + Zero + ", Policy id = " + a + ", policy result = Failed", bad));
            s.Mode = Modes.Agent;
            Item it = s.Find(MdmWatch.ScriptKey(a));
            string d = it != null ? it.Get(InfoKeys.ImeFailDetails) : null;
            T.Eq("ErrorCode 0, signing failed: (Failure) the certificate is not trusted", d, "formats: the reader writes the form the rules read");
            Finder.Run(s, Now, true);
            Verdict v = it != null ? it.Verdict : null;
            T.Check(v != null && v.What != null && v.What.Contains("signature check failed ((Failure) the certificate is not trusted)"), "formats: S5 names the message: " + (v != null ? v.What : "no verdict"));
            // A message with a comma is one part.
            string c = ScriptLog.FailDetails("{\"ErrorCode\":5,\"ErrorMsg\":\"Access denied, try again\"}");
            T.Eq("ErrorCode 5, message: Access denied; try again", c, "formats: a comma in a message does not split it");
            string acct = ScriptLog.FailDetails("{\"ErrorCode\":5,\"ErrorMsg\":\"Run as CONTOSO\\\\kim failed in C:\\\\Windows\\\\Temp and C:\\\\Users\\\\kim\\\\x.ps1\"}");
            T.Check(acct != null && !acct.Contains("kim") && !acct.Contains("CONTOSO") && acct.Contains("<account>") && acct.Contains("C:\\Windows\\Temp"), "privacy: an account is taken out, a path is kept: " + acct);
        }

        // An error of an earlier run does not decide a later one.
        static void StaleDetails()
        {
            Item it = V301Data.Script("Contoso Setup",
                new object[] { 0, 3, State.Failed, 0, "Device" },
                new object[] { 60, 3, State.Succeeded, 0, "Device" },
                new object[] { 300, 9, State.Failed, 0, "User" });
            V301Data.Info(it, InfoKeys.ImeFailDetails, "ErrorCode 0, signing failed: (Failure)");
            TEvent e = new TEvent();
            e.TimeUtc = V301Data.T0.AddSeconds(3);
            e.Source = "IntuneManagementExtension";
            e.Text = ScriptVerdict.FailEvent + " (ErrorCode 0)";
            e.ItemKey = it.Key;
            it.Events.Add(e);
            Session s = V301ScriptTests.Sess(Modes.Intune, it);
            Verdict v = Reconciler.For(s, it, Now);
            T.Check(v != null && v.Code == VerdictCodes.DoneWithNote, "stale: the signing failure of run 1 is not the failure of run 3: " + (v != null ? v.Code : "none"));
            // The same failure in the last run decides it.
            TEvent e2 = new TEvent();
            e2.TimeUtc = V301Data.T0.AddSeconds(309);
            e2.Source = "IntuneManagementExtension";
            e2.Text = ScriptVerdict.FailEvent + " (ErrorCode 0)";
            e2.ItemKey = it.Key;
            it.Events.Add(e2);
            v = Reconciler.For(s, it, Now);
            T.Check(v != null && v.State == State.Failed && v.What.Contains("signature check failed"), "stale: a signing failure of the last run is said");
            // Old data without the event: the Info counts.
            Item old = V301Data.Script("Contoso Setup", new object[] { 0, 3, State.Failed, 0, "Device" });
            V301Data.Info(old, InfoKeys.ImeFailDetails, "ErrorCode 0, signing failed (Failure)");
            Verdict ov = Reconciler.For(V301ScriptTests.Sess(Modes.Intune, old), old, Now);
            T.Check(ov != null && ov.What.Contains("((Failure))"), "stale: the older form without a colon keeps its message: " + (ov != null ? ov.What : "none"));
        }

        static Item Win32(string key)
        {
            Item i = new Item();
            i.Key = key;
            i.Name = "Contoso Agent";
            i.Kind = Kinds.Win32App;
            i.PhaseKey = Phases.DeviceSetup;
            i.State = State.Installing;
            i.StartUtc = V301Data.T0;
            i.FirstUtc = V301Data.T0;
            i.LastUtc = V301Data.T0.AddMinutes(30);
            Attempt a = new Attempt();
            a.Index = 1;
            a.StartUtc = V301Data.T0;
            a.State = State.Installing;
            i.Attempts.Add(a);
            return i;
        }

        static void Ev(Item i, string source, int minutes, State? st, string text)
        {
            TEvent e = new TEvent();
            e.TimeUtc = V301Data.T0.AddMinutes(minutes);
            e.Source = source;
            e.Text = text;
            e.ItemKey = i.Key;
            if (st.HasValue) e.StateName = st.Value.ToString();
            i.Events.Add(e);
        }

        // W2 with the words of a DetectionState change ("Detection: detected").
        static void DetectedState()
        {
            Item i = Win32("win32:contoso-agent");
            Ev(i, "IntuneManagementExtension", 0, State.Installing, "Install started");
            Ev(i, "IntuneManagementExtension", 15, null, "Detection: detected");
            Ev(i, "IntuneManagementExtension", 30, State.Installing, "Enforcement state: in progress");
            Session s = V301ScriptTests.Sess(Modes.Intune, i);
            Verdict v = Reconciler.For(s, i, V301Data.T0.AddMinutes(40));
            T.Check(v != null && v.Code == VerdictCodes.InstalledWaiting, "detected: a DetectionState change counts as found: " + (v != null ? v.Code : "none"));
        }

        // W3 without a detection: its own chip and sub line, and a finding that says it waits for a restart.
        static void RestartChip()
        {
            Item i = Win32("win32:contoso-vpn");
            Ev(i, "IME registry", 10, State.Installing, "IME registry: waiting for reboot");
            V301Data.Info(i, "Status in the registry", "Waiting for reboot");
            Session s = V301ScriptTests.Sess(Modes.Agent, i);
            Finder.Run(s, V301Data.T0.AddMinutes(40), true);
            T.Eq(State.Pending, i.State, "restart: the app waits");
            T.Eq("Waiting for a restart", WatchHead.Chip(i), "restart: the chip");
            T.Eq("Win32 app · needs a restart", WatchHead.Sub(i, Now), "restart: the sub line");
            T.Check(i.Verdict != null && i.Verdict.Code == VerdictCodes.WaitsForRestart && AppVerdict.WaitsForRestart == VerdictCodes.WaitsForRestart, "restart: one code for it");
            Finding f = s.Findings.Find(delegate (Finding x) { return x.ItemKey == i.Key && x.Kind == FindingKinds.Reconciled; });
            T.Check(f != null && f.Title == "Contoso Agent waits for a restart" && f.Severity == 0, "restart: the finding says so and does not ask for attention");
            T.Eq(InfoKeys.MsiStatus, AppVerdict.MsiStatusKey, "keys: the MSI keys are in InfoKeys");
        }

        // A session from the agent as Overview reads it: the verdicts are worked out again there.
        sealed class Source : IOverviewSource
        {
            public Session S;
            public Exception Fail;
            public RemoteDeployment D;
            public string Customer { get { return "Contoso"; } }
            public string Kind { get { return OverviewKinds.Agents; } }
            public int RefreshSeconds { get { return 60; } }
            public IRemoteCatalog Catalog { get { return null; } }
            public List<RemoteDeployment> List(DateTime sinceUtc)
            {
                if (Fail != null) throw Fail;
                return new List<RemoteDeployment>(new RemoteDeployment[] { D });
            }
            public Session Load(RemoteDeployment d)
            {
                // A fresh copy, as from the upload: no verdict in it.
                return Session.FromJson(S.ToJson());
            }
        }

        internal static Session OfficeOnly(DateTime now)
        {
            List<Obs> obs = new MdmWatch().Read(V301Data.Office(), now);
            foreach (Obs o in obs) if (o.ItemKey != null && o.ItemKey.StartsWith("office:", StringComparison.Ordinal)) o.PhaseKey = Phases.DeviceSetup;
            Session s = Build(obs);
            s.Mode = Modes.Agent;
            s.Computer = "CONTOSO-PC01";
            return s;
        }

        static void OverviewReconciles()
        {
            Session s = OfficeOnly(Now.AddHours(-2));
            Item o = s.Find("office:" + V301Data.PolicyId);
            T.Check(o != null && o.State == State.Installing && o.Verdict == null, "overview: the upload holds no verdict");
            Source src = new Source();
            src.S = s;
            src.D = new RemoteDeployment();
            src.D.Key = "sessions/contoso-pc01.json.gz";
            src.D.Device = "CONTOSO-PC01";
            src.D.StartUtc = Now.AddHours(-3);
            src.D.LastUtc = Now.AddMinutes(-5);
            src.D.State = State.Installing;
            src.D.StateText = "Installing";
            OverviewSnapshot snap = new OverviewLoader(new IOverviewSource[] { src }).Read(Now, true);
            T.Eq(1, snap.Devices.Count, "overview: one device");
            if (snap.Devices.Count != 1) return;
            OverviewDevice d = snap.Devices[0];
            T.Check(d.S != null && d.Waiting, "overview: it only waits for Intune");
            T.Eq("Microsoft 365 Apps for enterprise", d.WaitsForIntune, "overview: what it waits for");
            T.Check(d.Running(Now), "overview: in Now while the ESP has not ended");
            OverviewData data = OverviewModel.Build(snap, new OverviewFilter(), Now, Now.AddHours(-9), null);
            T.Check(data.Now.Count == 1 && data.Now[0].WaitsFor == "Waiting for Intune: Microsoft 365 Apps for enterprise", "overview: the right side says it");
        }

        sealed class Store : ISecretStore
        {
            readonly Dictionary<string, string> d = new Dictionary<string, string>();
            public void Save(string name, string value) { if (value == null) d.Remove(name); else d[name] = value; }
            public string Load(string name) { string v; return d.TryGetValue(name, out v) ? v : null; }
        }

        static void OverviewRotationHint()
        {
            Source src = new Source();
            src.S = OfficeOnly(Now);
            src.Fail = new StoreException("Server failed to authenticate the request. AuthenticationFailed (403).");
            Func<ISecretStore> was = OverviewLoader.RotationSecrets;
            try
            {
                Store st = new Store();
                LinkRotation.Seen.Save(st, "Contoso", new DateTime(2026, 12, 16, 8, 16, 36, DateTimeKind.Utc));
                OverviewLoader.RotationSecrets = delegate { return st; };
                OverviewSnapshot snap = new OverviewLoader(new IOverviewSource[] { src }).Read(Now, true);
                T.Check(snap.Failed.Count == 1, "rotation: the source could not be read");
                string hint = snap.Failed.Count == 1 ? snap.Failed[0].Hint : "";
                T.Check(hint.StartsWith("The links were renewed on another PC at " + new DateTime(2026, 12, 16, 8, 16, 36, DateTimeKind.Utc).ToLocalTime().ToString("HH:mm"), StringComparison.Ordinal) && hint.EndsWith(LinkRotation.GetNewLinksTodo, StringComparison.Ordinal), "rotation: Overview says where the links went: " + hint);
                T.Check(OverviewModel.ProblemLine(snap.Failed).Contains("renewed on another PC"), "rotation: the head line carries it");
                OverviewLoader.RotationSecrets = null;
                snap = new OverviewLoader(new IOverviewSource[] { src }).Read(Now, true);
                T.Check(snap.Failed.Count == 1 && snap.Failed[0].Hint.StartsWith("The links were renewed on another PC. ", StringComparison.Ordinal), "rotation: without a time seen, no time");
                src.Fail = new StoreException("The disk is full.");
                snap = new OverviewLoader(new IOverviewSource[] { src }).Read(Now, true);
                T.Check(snap.Failed.Count == 1 && (snap.Failed[0].Hint ?? "").IndexOf("renewed", StringComparison.Ordinal) < 0, "rotation: other errors say nothing of it");
            }
            finally { OverviewLoader.RotationSecrets = was; }
        }

        static void RotationMatch()
        {
            T.Check(LinkRotation.ForFailure("The remote server returned an error: (403) Forbidden.", null, null) != null, "rotation: 403");
            T.Check(LinkRotation.ForFailure("HTTP 403", null, null) != null, "rotation: HTTP 403");
            T.Check(LinkRotation.ForFailure("AuthenticationFailed", null, null) != null, "rotation: AuthenticationFailed");
            T.Check(LinkRotation.ForFailure("Could not reach it at 14:03.", null, null) == null, "rotation: a time is not 403");
            T.Check(LinkRotation.ForFailure("Read 14030 bytes, then it stopped.", null, null) == null, "rotation: a number is not 403");
            T.Check(LinkRotation.ForFailure(null, null, null) == null, "rotation: nothing");
        }

        // Decision 4: the live view page gets the chip; an item without a verdict has none; the schema takes both, and an old
        // summary without the key.
        static void LiveChip()
        {
            Session s = OfficeOnly(Now.AddHours(-2));
            Item o = s.Find("office:" + V301Data.PolicyId);
            o.Percent = 100;
            Finder.Run(s, Now, true);
            LiveViewDoc doc = LiveViewSummary.Build(s, LiveViewFixtures.Options("hide", "show", false), LiveViewFixtures.Did, LiveViewFixtures.Sid, 1, Now);
            string json = Encoding.UTF8.GetString(doc.Json);
            Dictionary<string, object> j = ImeJson.Parse(json) as Dictionary<string, object>;
            T.Check(j != null, "live: the summary is JSON");
            if (j == null) return;
            Dictionary<string, object> it = null;
            foreach (object x in (List<object>)j["items"]) if ((string)((Dictionary<string, object>)x)["name"] == "Microsoft 365 Apps for enterprise") it = (Dictionary<string, object>)x;
            T.Check(it != null, "live: the Office item is listed");
            if (it == null) return;
            T.Eq("Installed · Intune waiting", it["chip"] as string, "live: the verdict chip goes to the page");
            T.Check(it["pct"] == null, "live: no 100 % for an item that waits");
            T.Eq("waiting", (string)it["state"], "live: the state is the reconciled one for old pages");
            Dictionary<string, object> schema = LiveViewSchema.Load("summary.schema.json");
            T.Check(schema != null, "live: the schema is there");
            if (schema == null) return;
            T.Eq(null, LiveViewSchema.Validate(j, schema), "live: the summary with a chip fits the schema");
            it.Remove("chip");
            T.Eq(null, LiveViewSchema.Validate(j, schema), "live: a summary of an older agent without it fits too");
            Session plain = LiveViewFixtures.AutopilotRunning();
            Dictionary<string, object> pj = ImeJson.Parse(Encoding.UTF8.GetString(LiveViewSummary.Build(plain, LiveViewFixtures.Options("hide", "show", false), LiveViewFixtures.Did, LiveViewFixtures.Sid, 1, LiveViewFixtures.Now).Json)) as Dictionary<string, object>;
            bool any = false;
            foreach (object x in (List<object>)pj["items"]) if (((Dictionary<string, object>)x).ContainsKey("chip")) any = true;
            T.Check(!any, "live: items without a verdict have no chip");
        }
    }
}
