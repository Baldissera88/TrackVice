namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    // 3.0.1 end to end: a session built the way the agent builds it, through the readers, from log lines and registry values
    // like the owner's test device (made-up names): a platform script that succeeded as System and was reported failed for
    // the user with error code 0, and Microsoft 365 Apps that is installed while the Office CSP waits for a channel switch.
    // Then what the Watch view (both layouts), Overview and the live view page say about it.
    public static class V301CaseTests
    {
        public static readonly DateTime Start = new DateTime(2026, 12, 15, 21, 50, 17, DateTimeKind.Utc);
        public static readonly DateTime Now = new DateTime(2026, 12, 16, 9, 30, 0, DateTimeKind.Utc);
        const string Zero = "00000000-0000-0000-0000-000000000000";
        const string User = "5d1c7b2e-3a4f-4b6c-9d8e-7f6a5b4c3d2e";
        public const string Autopatch = "bd9d626e-4c1a-4e2b-9f3d-6a7b8c9d0e1f";
        public const string AgentScript = "7a2b3c4d-5e6f-4a1b-8c2d-3e4f5a6b7c8d";
        static readonly DateTime T0 = new DateTime(2026, 12, 15, 22, 0, 0, DateTimeKind.Utc);

        public static void Run()
        {
            Session s = Build();
            string outPath = Environment.GetEnvironmentVariable("TV_CASE_OUT");
            if (!string.IsNullOrEmpty(outPath)) File.WriteAllText(outPath, s.ToJson());
            Finder.Run(s, Now, true);
            Script(s);
            Office(s);
            Head(s);
            Overview(s);
            Again(s);
        }

        static LogLine L(string text, DateTime utc, string file)
        {
            LogLine l = new LogLine();
            l.Text = text;
            l.Raw = text;
            l.Utc = utc;
            l.File = file;
            l.LineNo = (int)(utc - Start).TotalSeconds;
            l.Thread = "7";
            return l;
        }

        static Obs Simple(DateTime t, string key, string name, string kind, string phase, State st, string text)
        {
            Obs o = new Obs();
            o.TimeUtc = t;
            o.Source = "ESP";
            o.ItemKey = key;
            o.ItemName = name;
            o.ItemKind = kind;
            o.PhaseKey = phase;
            o.State = st;
            o.Text = text;
            o.NewAttempt = st == State.Installing;
            return o;
        }

        // The session as the agent uploads it (before Finder.Run, which the app runs on every upload).
        public static Session Build()
        {
            List<Obs> all = new List<Obs>();
            ImeLogParser ime = new ImeLogParser("IntuneManagementExtension");
            ImeLogParser exe = new ImeLogParser("AgentExecutor");
            string zeroPs = "C:\\Program Files (x86)\\Microsoft Intune Management Extension\\Policies\\Scripts\\" + Zero + "_" + Autopatch + ".ps1";
            string userPs = "C:\\Program Files (x86)\\Microsoft Intune Management Extension\\Policies\\Scripts\\" + User + "_" + Autopatch + ".ps1";
            // Run 1: as System, success.
            ime.Read(L("[PowerShell] Processing policy with id = " + Autopatch + " for user " + Zero, T0, "ime.log"), all);
            exe.Read(L("Adding argument -executionPolicy bypass -file \"" + zeroPs + "\"", T0.AddSeconds(1), "agentexecutor.log"), all);
            exe.Read(L("PowerShell path is C:\\Windows\\System32\\WindowsPowerShell\\v1.0\\powershell.exe", T0.AddSeconds(1), "agentexecutor.log"), all);
            exe.Read(L("Powershell exit code is 0", T0.AddSeconds(3), "agentexecutor.log"), all);
            ime.Read(L("[PowerShell] User Id = " + Zero + ", Policy id = " + Autopatch + ", policy result = Success", T0.AddSeconds(3), "ime.log"), all);
            // Run 2: again for the user; PowerShell exits 0, the IME reports Failed with ErrorCode 0.
            DateTime t2 = T0.AddMinutes(5).AddSeconds(10);
            ime.Read(L("[PowerShell] Processing policy with id = " + Autopatch + " for user " + User, t2, "ime.log"), all);
            exe.Read(L("Adding argument -executionPolicy bypass -file \"" + userPs + "\"", t2.AddSeconds(1), "agentexecutor.log"), all);
            exe.Read(L("PowerShell path is C:\\Windows\\System32\\WindowsPowerShell\\v1.0\\powershell.exe", t2.AddSeconds(1), "agentexecutor.log"), all);
            exe.Read(L("Powershell exit code is 0", t2.AddSeconds(8), "agentexecutor.log"), all);
            ime.Read(L("[PowerShell] User Id = " + User + ", Policy id = " + Autopatch + ", policy result = Failed", t2.AddSeconds(9), "ime.log"), all);
            ime.Read(L("[PowerShell] Fail, the details are {\"Version\":1,\"SigningCode\":649,\"EncryptionCode\":650,\"SigningMsg\":\"(Success)\",\"EncryptionMsg\":\"(Success)\",\"ErrorCode\":0,\"ExecutionMsg\":\"(Success)\"}", t2.AddSeconds(9), "ime.log"), all);
            // The next policy is the agent's own script; the run-as-System line is about it.
            ime.Read(L("[PowerShell] Processing policy with id = " + AgentScript + " for user " + User, t2.AddSeconds(10), "ime.log"), all);
            ime.Read(L("[PowerShell] The policy needs be run as System", t2.AddSeconds(15), "ime.log"), all);
            ime.Read(L("[PowerShell] User Id = " + User + ", Policy id = " + AgentScript + ", policy result = Success", t2.AddSeconds(40), "ime.log"), all);

            // The registry of the IME: both results of the script.
            MemoryRegistry r = V301Data.Office();
            r.Sz(MdmWatch.Scripts + "\\" + Zero + "\\" + Autopatch, "Result", "Success");
            r.Dword(MdmWatch.Scripts + "\\" + Zero + "\\" + Autopatch, "ErrorCode", 0);
            r.Sz(MdmWatch.Scripts + "\\" + Zero + "\\" + Autopatch, "LastUpdatedTimeUtc", "12/15/2026 22:00:03");
            r.Sz(MdmWatch.Scripts + "\\" + User + "\\" + Autopatch, "Result", "Failed");
            r.Dword(MdmWatch.Scripts + "\\" + User + "\\" + Autopatch, "ErrorCode", 0);
            r.Sz(MdmWatch.Scripts + "\\" + User + "\\" + Autopatch, "LastUpdatedTimeUtc", "12/15/2026 22:05:19");
            MdmWatch w = new MdmWatch();
            List<Obs> reg = w.Read(r, T0.AddMinutes(10));
            // The Office CSP item is in the Device setup phase of the ESP.
            foreach (Obs o in reg) if (o.ItemKey != null && o.ItemKey.StartsWith("office:", StringComparison.Ordinal)) o.PhaseKey = Phases.DeviceSetup;
            all.AddRange(reg);

            // Other items of the deployment, done.
            all.Add(Simple(Start.AddMinutes(1), "policy:wifi", "Wi-Fi: Contoso", Kinds.Profile, Phases.DeviceSetup, State.Succeeded, "Applied"));
            all.Add(Simple(Start.AddMinutes(25), "store:companyportal", "Company Portal", Kinds.StoreApp, Phases.AccountSetup, State.Installing, "Installing"));
            all.Add(Simple(Start.AddMinutes(26), "store:companyportal", "Company Portal", Kinds.StoreApp, Phases.AccountSetup, State.Succeeded, "Installed"));
            // A restart at 21:52 whose start of Windows was never logged.
            Obs rs = Simple(Start.AddMinutes(2), "restart:3", "Restart", Kinds.Restart, Phases.Restarts, State.Installing, "Restart requested");
            rs.Source = "System";
            all.Add(rs);

            all.Sort(delegate (Obs a, Obs b) { return a.TimeUtc.CompareTo(b.TimeUtc); });
            Session s = new Session();
            s.Mode = Modes.Agent;
            s.Computer = "CONTOSO-PC01";
            Tracker t = new Tracker(s);
            t.ApplyAll(all);
            // The Office CSP tried again all night: only its Info changes.
            string cfg = r.Get(MdmWatch.Office + "\\" + V301Data.PolicyId, "").Data;
            r.Sz(MdmWatch.Office + "\\" + V301Data.PolicyId, "", cfg);
            t.ApplyAll(w.Read(r, Now.AddMinutes(-8)));
            s.SavedUtc = Now.AddMinutes(-1);
            s.ClockUtc = s.SavedUtc;
            // The names Intune gives them (made up).
            Item ap = s.Find(MdmWatch.ScriptKey(Autopatch));
            if (ap != null) ap.Name = "Contoso Workplace - Autopatch Client Setup v2";
            Item g = s.Find(MdmWatch.ScriptKey(AgentScript));
            if (g != null) g.Name = "TrackVice agent \u00b7 Contoso";
            return s;
        }

        static void Script(Session s)
        {
            Item it = s.Find(MdmWatch.ScriptKey(Autopatch));
            T.Check(it != null, "case script: the item is there");
            if (it == null) return;
            T.Eq(2, it.Attempts.Count, "case script: two runs");
            T.Eq(State.Succeeded, it.State, "case script: done");
            T.Check(it.Verdict != null && it.Verdict.Code == VerdictCodes.DoneWithNote, "case script: done with a note");
            T.Eq("Done", WatchHead.Chip(it), "case script: chip (both layouts)");
            T.Eq("Script \u00b7 finished: success \u00b7 note", WatchHead.Sub(it, Now), "case script: sub line");
            T.Eq("Reported failed", WatchHead.AttemptState(it, it.Current), "case script: the second run in the attempt list");
            WatchHead.Explain e = WatchHead.Of(s, it, Now);
            string at1 = Txt.LocalTime(T0.AddSeconds(3)), at2 = Txt.LocalTime(T0.AddMinutes(5).AddSeconds(19));
            T.Check(!e.Bad && e.What.Contains(at1) && e.What.Contains(at2), "case script: what happened names both runs: " + e.What);
            T.Check(e.What.Contains("for the user") && e.What.Contains("PowerShell exited with 0"), "case script: the user run and the exit code");
            T.Check(e.What.Contains("also assigned to a user group") && !e.What.Contains("needs be run as System"), "case script: why, and the run-as-System line is not this script's");
            T.Check(e.Todo.StartsWith("Nothing is needed on this device.", StringComparison.Ordinal), "case script: what to do: " + e.Todo);
            foreach (Finding f in s.Findings)
            {
                T.Check((f.Message ?? "").IndexOf("exit code 0", StringComparison.Ordinal) < 0, "case: no finding says exit code 0: " + f.Title);
                if (f.ItemKey == it.Key) T.Check(f.Severity == 0, "case script: its finding asks for nothing: " + f.Title);
            }
            Phase p = s.FindPhase(Phases.Scripts);
            T.Check(p != null && p.FailedCount == 0, "case script: the phase has no failure");
            Item agent = s.Find(MdmWatch.ScriptKey(AgentScript));
            T.Check(agent != null && agent.Get(InfoKeys.ImeRunAsSystem) == "yes", "case script: the run-as-System line belongs to the next policy");
            T.Check(it.Get(InfoKeys.ImeRunAsSystem) == null, "case script: not to the Autopatch script");
            foreach (Pair x in it.Info) T.Check(x.Value == null || x.Value.IndexOf(User, StringComparison.OrdinalIgnoreCase) < 0, "case script: no user ID in Info " + x.Key);
        }

        static void Office(Session s)
        {
            Item o = s.Find("office:" + V301Data.PolicyId);
            T.Check(o != null, "case office: the item is there");
            if (o == null) return;
            T.Eq(State.Pending, o.State, "case office: waits, not installing");
            T.Check(o.Verdict != null && o.Verdict.Code == VerdictCodes.InstalledWaiting, "case office: installed, Intune waiting (O2)");
            T.Eq("Installed \u00b7 Intune waiting", WatchHead.Chip(o), "case office: chip");
            T.Eq("Office \u00b7 status 997 \u00b7 tried 12\u00d7", WatchHead.Sub(o, Now), "case office: sub line");
            T.Check(o.Percent == null && !ItemClock.ShowPercent(o), "case office: no 100 %");
            string time = WatchHead.Time(o, Now);
            T.Check(time.StartsWith("11 h", StringComparison.Ordinal), "case office: the time is how long it waits: " + time);
            T.Eq("Waiting for", ItemClock.ListTime(o, Now).Length > 0 ? "Waiting for" : "", "case office: the classic list has a waiting time");
            WatchHead.Explain e = WatchHead.Of(s, o, Now);
            T.Check(e.What.Contains("16.0.20625.20232 is installed") && e.What.Contains("status 997") && e.What.Contains("tried 12 times"), "case office: what happened: " + e.What);
            T.Check(e.What.Contains("Semi-Annual Enterprise Channel") && e.What.Contains("Monthly Enterprise Channel") && e.What.Contains("every 16 min"), "case office: why");
            T.Check(e.What.Contains("Waiting for 11 h"), "case office: how long, never 0 s");
            T.Check(e.What.IndexOf("0 s", StringComparison.Ordinal) < 0 && e.What.IndexOf("100 %", StringComparison.Ordinal) < 0, "case office: no 0 s and no 100 %");
            T.Check(e.Todo.Contains("OfficeC2RClient.exe"), "case office: what to do");
            bool stuck = false, failed = false;
            foreach (Finding f in s.Findings) if (f.ItemKey == o.Key) { if (f.Kind == FindingKinds.Stuck) stuck = true; if (f.Kind == FindingKinds.Failed) failed = true; }
            T.Check(!stuck && !failed, "case office: no stuck or failed finding");
            T.Check(!o.Verdict.Attention, "case office: not needing attention before 24 h");
            Verdict later = Reconciler.For(s, o, Now.AddHours(14));
            T.Check(later != null && later.Attention, "case office: it does after 24 h");
        }

        static void Head(Session s)
        {
            Item r = s.Find("restart:3");
            T.Check(r != null, "case head: the restart is there");
            if (r == null) return;
            T.Check(r.State == State.Succeeded && r.Verdict != null && r.Verdict.Code == VerdictCodes.DoneWithNote, "case head: the restart without a start of Windows is over once the device worked on");
            T.Check(r.Verdict.What.Contains("No start of Windows was logged"), "case head: and says so");
            T.Eq(0, s.CountActive, "case head: nothing runs any more");
            List<OffSpan> spans = OffTime.Spans(s);
            T.Check(spans.Count == 1 && spans[0].ToUtc.HasValue && spans[0].ToUtc.Value <= T0.AddSeconds(5), "case head: the open restart ends at the next news, not now");
            Item script = s.Find(MdmWatch.ScriptKey(Autopatch));
            TimeSpan? took = ItemClock.RunningTime(script, Now);
            T.Check(took.HasValue && took.Value > TimeSpan.Zero, "case head: the script has its run time, not 0 s");
            T.Eq(0, s.Count(State.Failed), "case head: nothing failed");
            State overall = WatchHead.Overall(s, false);
            T.Eq(State.Pending, overall, "case head: the deployment waits");
            T.Eq("Waiting for Intune: Microsoft 365 Apps for enterprise", WatchHead.Title(s, overall), "case head: the title says for what");
            double pct = OverallProgress.Percent(s, Now, null);
            T.Check(pct >= 80 && pct < 100, "case head: Office is installed, so the ring is nearly full, not done: " + pct);
            T.Check(DeploymentEstimate.Make(s, Now, TimeSpan.Zero, null) == null, "case head: no time left is guessed for a wait on Intune");
            string el = OffTime.Elapsed(s, Now);
            T.Check(el.IndexOf("off 11 h", StringComparison.Ordinal) < 0 && el.IndexOf("off 12 h", StringComparison.Ordinal) < 0, "case head: the device is not off all night: " + el);
        }

        static void Overview(Session s)
        {
            OverviewDevice d = new OverviewDevice();
            d.Customer = "Contoso";
            d.Kind = OverviewKinds.Agents;
            d.S = s;
            d.D = new RemoteDeployment();
            d.D.Device = s.Computer;
            d.D.StartUtc = Start;
            d.D.LastUtc = Now.AddMinutes(-8);
            // An agent before 3.0.1 put the failed script in the list.
            d.D.State = State.Failed;
            d.D.StateText = "1 failed";
            T.Check(!d.HasFailed, "case overview: not failed");
            T.Check(d.Waiting, "case overview: only waits for Intune");
            OverviewSnapshot snap = new OverviewSnapshot();
            snap.ReadUtc = Now;
            snap.Agents = true;
            snap.Devices.Add(d);
            OverviewData data = OverviewModel.Build(snap, new OverviewFilter(), Now, Now.AddHours(-24), null);
            int attention = 0;
            foreach (AttentionTile a in data.Attention) if (a.Level > 0) attention++;
            T.Eq(0, attention, "case overview: nothing needs attention");
            bool counted = data.Now.Count == 1 || d.Finished(Now);
            T.Check(counted, "case overview: the device is counted (Now " + data.Now.Count + ", finished " + d.Finished(Now) + ", running " + d.Running(Now) + ")");
        }

        // The app runs Finder again on every upload and after a load; the result is the same.
        static void Again(Session s)
        {
            string before = Snapshot(s);
            Finder.Run(s, Now, true);
            T.Eq(before, Snapshot(s), "case: a second run gives the same states, verdicts and findings");
            Session loaded = Session.FromJson(s.ToJson());
            Finder.Run(loaded, Now, true);
            T.Eq(before, Snapshot(loaded), "case: saved and loaded again, the same");
        }

        static string Snapshot(Session s)
        {
            System.Text.StringBuilder b = new System.Text.StringBuilder();
            foreach (Item i in s.Items) b.Append(i.Key).Append('=').Append(i.State).Append('/').Append(i.Verdict != null ? i.Verdict.Code : "").Append(';');
            foreach (Finding f in s.Findings) b.Append(f.Kind).Append(':').Append(f.ItemKey).Append(':').Append(f.Severity).Append(';');
            return b.ToString();
        }
    }
}
