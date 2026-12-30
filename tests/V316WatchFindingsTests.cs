namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.1.6, Watch: findings for an enrollment that does not start, advice for the codes that had none, No progress that
    // knows slow steps, and status messages in another language.
    public static class V316WatchFindingsTests
    {
        static readonly DateTime T0 = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);

        public static void Run()
        {
            Profile();
            ProfileCame();
            Refused();
            Tpm();
            Registration();
            Codes();
            Slow();
            OtherLanguage();
            Restarts();
            HexExit();
            Split();
        }

        static List<Obs> M(string channel, int id, string message, double min, params object[] p)
        {
            return AutopilotEvents.Map(channel, id, p, message, T0.AddMinutes(min), 1);
        }

        static Session Build(List<Obs> o, double now)
        {
            Session s = new Session();
            new Tracker(s).ApplyAll(o);
            Finder.Run(s, T0.AddMinutes(now), true);
            return s;
        }

        static Finding Of(Session s, string kind)
        {
            foreach (Finding f in s.Findings) if (f.Kind == kind) return f;
            return null;
        }

        static void Profile()
        {
            foreach (int id in new int[] { 314, 707, 172, 185, 115 })
            {
                Session s = Build(M(AutopilotEvents.Autopilot, id, null, 1, unchecked((int)0x80070002)), 5);
                Finding f = Of(s, FindingKinds.Enrollment);
                T.Check(f != null && f.Severity == 2 && !string.IsNullOrEmpty(f.Hint), "profile: event " + id + " is a finding with advice");
                if (f == null) continue;
                T.Eq(State.Failed, WatchHead.Overall(s, false), "profile: Watch does not say No news");
                T.Eq(f.Title, WatchHead.Title(s, State.Failed), "profile: the head says why");
                T.Check(!WatchHead.Line(s, State.Failed).StartsWith("Nothing has been seen", StringComparison.Ordinal), "profile: nor that nothing was seen");
            }
            Obs o = new Obs();
            o.TimeUtc = T0; o.Source = "Autopilot"; o.Severity = 1; o.Text = "Event 807: ZtdDeviceIsNotRegistered";
            T.Eq("The device is not registered in Autopilot", (Of(Build(new List<Obs> { o }, 1), FindingKinds.Enrollment) ?? new Finding()).Title, "profile: the name Windows itself gives");
        }

        static void ProfileCame()
        {
            List<Obs> o = M(AutopilotEvents.Autopilot, 314, null, 1);
            o.AddRange(M(AutopilotEvents.Autopilot, 161, null, 3));
            T.Check(Of(Build(o, 5), FindingKinds.Enrollment) == null, "profile: none once a later download worked");
            o = M(AutopilotEvents.Autopilot, 707, null, 1, 5);
            o.AddRange(M(AutopilotEvents.MdmAdmin, 72, null, 9));
            T.Check(Of(Build(o, 10), FindingKinds.Enrollment) == null, "profile: none once the device enrolled");
        }

        static void Refused()
        {
            foreach (string code in new string[] { "0x80180014", "0x80180018", "0x801C0003" })
            {
                Obs o = new Obs();
                o.TimeUtc = T0; o.Source = "MDM"; o.Severity = 2; o.Text = "Event 71: MDM Enroll: Failed (" + code + ")";
                Session s = Build(new List<Obs> { o }, 1);
                Finding f = Of(s, FindingKinds.Enrollment);
                T.Check(f != null && f.Title.EndsWith(code, StringComparison.OrdinalIgnoreCase) && f.Hint == Errors.Hint(Convert.ToInt64(code.Substring(2), 16)), "refused: " + code + " has its own finding and advice");
            }
            Obs other = new Obs();
            other.TimeUtc = T0; other.Source = "MDM"; other.Severity = 2; other.Text = "Event 404: MDM ConfigurationManager: Command failure status. Result: (0x86000011).";
            T.Check(Of(Build(new List<Obs> { other }, 1), FindingKinds.Enrollment) == null, "refused: a policy error is no enrollment error");
        }

        static void Tpm()
        {
            Session s = Build(M(AutopilotEvents.Autopilot, 230, null, 1, unchecked((int)0x81039001), 60000), 2);
            Finding f = Of(s, FindingKinds.Failed);
            T.Check(f != null && !string.IsNullOrEmpty(f.Hint), "TPM: a code TrackVice knows has advice");
            s = Build(M(AutopilotEvents.Autopilot, 243, null, 1), 2);
            f = Of(s, FindingKinds.Failed);
            T.Check(f != null && (f.Hint ?? "").Contains("TPM 2.0"), "TPM: and a failure without a code too");
        }

        static void Registration()
        {
            // 0x801C03F2. The code 0x801C001D means that hybrid join is not set up in the domain, and gives no finding.
            List<Obs> o = M(AutopilotEvents.Registration, 304, null, 0, -2145647630);
            o.AddRange(M(AutopilotEvents.Registration, 305, null, 20, -2145647630));
            T.Check(Of(Build(o, 25), AutopilotFlow.HybridJoin) == null, "hybrid join: no finding in the first half hour");
            Session s = Build(o, 45);
            Finding f = Of(s, AutopilotFlow.HybridJoin);
            T.Check(f != null && f.Severity == 1 && f.ItemKey == AutopilotEvents.JoinKey && f.Title.Contains("45 min") && f.Hint.Contains("dsregcmd"), "hybrid join: after it one, with what to check");
            o.AddRange(M(AutopilotEvents.Registration, 306, null, 40));
            T.Check(Of(Build(o, 90), AutopilotFlow.HybridJoin) == null, "hybrid join: none when it registered");
        }

        static void Codes()
        {
            foreach (long c in new long[] { 0x80180014, 0x80180018, 0x801C0003, 0x801C03EA, 0x801C03ED, 0x81039001, 0x81039023, 0x80070774, 0x80072EFD, 0x800705B4, 0x87D01106, 1, 2, 1625, 60001 })
            {
                T.Check(!string.IsNullOrEmpty(Errors.Meaning(c)), "codes: " + Errors.Short(c) + " has a meaning");
                T.Check(!string.IsNullOrEmpty(Errors.Hint(c)), "codes: " + Errors.Short(c) + " has a next step");
                T.Eq(Errors.Hint(c), Errors.Hint(unchecked((int)(uint)c)), "codes: signed or not");
            }
            T.Check(Errors.Hint(4242) == null && Errors.HintOrOwn(4242).Contains("installer or script itself"), "codes: one TrackVice does not know says where it comes from");
            T.Check(Errors.HintOrOwn(0x80012345) == null, "codes: an unknown HRESULT gets no such claim");
            T.Check(ErrorBase.Meaning(0x80070001) == null, "codes: exit code 1 says nothing about 0x80070001");
        }

        static Session Step(string name, string kind)
        {
            Obs o = new Obs();
            o.TimeUtc = T0; o.ItemKey = "x"; o.ItemName = name; o.ItemKind = kind; o.PhaseKey = kind == Kinds.Step ? Phases.WinPE : Phases.IntuneApps; o.State = State.Installing;
            Session s = new Session();
            new Tracker(s).ApplyAll(new List<Obs> { o });
            return s;
        }

        static Finding Stuck(string name, string kind, double min)
        {
            Session s = Step(name, kind);
            Finder.Run(s, T0.AddMinutes(min), true);
            return Of(s, FindingKinds.Stuck);
        }

        static void Slow()
        {
            T.Check(Stuck("Apply Operating System", Kinds.Step, 17) == null, "slow: an image may be silent for 17 min");
            Finding f = Stuck("Apply Operating System", Kinds.Step, 50);
            T.Check(f != null && f.Hint.Contains("smsts.log") && !f.Hint.Contains("install command"), "slow: not for 50, and the advice fits a step");
            T.Check(Stuck("Microsoft 365 Apps", Kinds.Win32App, 25) == null && Stuck("Microsoft 365 Apps", Kinds.Win32App, 45) != null, "slow: Office has twice its expected time");
            f = Stuck("Contoso VPN", Kinds.Win32App, 16);
            T.Check(f != null && f.Hint.Contains("silent"), "slow: an app as before");
            Session s = Step("Betriebssystem anwenden", Kinds.Step);
            s.Items[0].Set("Command line", "OSDApplyOS.exe /image:P01,1");
            T.Check(Finder.KnownSlow(s.Items[0]), "slow: a renamed step is known by its program");
        }

        static Dictionary<string, object> Row(long id, string text, string action)
        {
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["LastStatusMsgID"] = id;
            r["LastStatusMsgName"] = text;
            r["ActionName"] = action;
            return r;
        }

        static void OtherLanguage()
        {
            T.Eq(TsMessage.StepDone, TsMessage.Of(Row(11134, "Die Aktion wurde erfolgreich ausgef\u00fchrt.", "Partition Disk")).Kind, "language: a step that is done");
            T.Eq(TsMessage.StepFailed, TsMessage.Of(Row(11135, "Fehler beim Ausf\u00fchren.", "Partition Disk")).Kind, "language: one that failed");
            T.Eq(TsMessage.TsFailed, TsMessage.Of(Row(11141, "Fehler.", "")).Kind, "language: a run that failed");
            T.Eq(TsMessage.StepFailed, TsMessage.Of(Row(11134, "The task sequence execution engine failed executing an action", "A")).Kind, "language: English words still decide before the number");
        }

        static void Restarts()
        {
            T.Eq("TrustedInstaller / Windows Update", TrackVice.Restarts.Requester(@"C:\Windows\system32\svchost.exe", "Operativsystem: Opgradering (planlagt)", "0x80020003", "", "NT AUTHORITY\\SYSTEM"), "restart: the reason code tells it on a Danish Windows");
            T.Eq("svchost.exe", TrackVice.Restarts.Requester(@"C:\Windows\system32\svchost.exe", "Andet", "0x0", "", "NT AUTHORITY\\SYSTEM"), "restart: another reason does not");
        }

        static void HexExit()
        {
            LogLine l = new LogLine();
            l.Text = "[Win32App] lpExitCode 0x80070643 for app 11111111-2222-4333-8444-555555555555";
            l.Utc = T0;
            List<Obs> o = new List<Obs>();
            new ImeLogParser("IntuneManagementExtension").Read(l, o);
            long? c = null;
            foreach (Obs x in o) if (x.ExitCode.HasValue) c = x.ExitCode;
            T.Check(!c.HasValue || c.Value == unchecked((int)0x80070643), "exit code: a hex code is not read as 0: " + c);
            T.Eq(unchecked((int)0x80070643), (int)Errors.Parse("0x80070643").Value, "exit code: parsed");
            Session s = Step("App", Kinds.Win32App);
            s.Items[0].ExitCode = unchecked((int)0x87D00324);
            string shown = null;
            foreach (ItemFact f in ItemFacts.Of(s, s.Items[0], T0, null)) if (f.Label == "Exit code") shown = f.Value;
            T.Eq("0x87D00324", shown, "exit code: the facts write it as the chip does");
        }

        static void Split()
        {
            Session s = Step("Contoso VPN", Kinds.Win32App);
            s.Items[0].State = State.Failed;
            s.Items[0].ExitCode = 1620;
            Finder.Run(s, T0.AddMinutes(1), true);
            WatchHead.Explain e = WatchHead.Of(s, s.Items[0], T0.AddMinutes(1));
            T.Check(!string.IsNullOrEmpty(e.Todo) && !e.Todo.StartsWith("The file is often damaged", StringComparison.Ordinal), "advice: What to do starts with what to do: " + e.Todo);
            T.Check(e.What.Contains("Likely why:"), "advice: and the cause is with what happened");
        }
    }
}
