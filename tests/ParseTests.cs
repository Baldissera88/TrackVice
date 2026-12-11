namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Text;
    using System.Threading;

    // Reading deployments correctly from sample logs and registry values: clock changes, cut and rolled-over logs,
    // IME states written as numbers, supersedence, Store apps (new), task sequence conditions and localized dates.
    public static class ParseTests
    {
        static readonly DateTime T0 = new DateTime(2026, 11, 11, 10, 0, 0, DateTimeKind.Utc);
        static int n;

        public static void Run()
        {
            ClockGoesForward();
            ClockGoesBack();
            CutRecords();
            RolledOver();
            RollOrder();
            ImeNumbers();
            Supersedence();
            StoreApps();
            TaskSequence();
            LocalizedDates();
        }

        // Central European time, built here so the test does not depend on the time zones of the machine.
        static TimeZoneInfo Cet()
        {
            TimeZoneInfo.TransitionTime start = TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 2, 0, 0), 3, 5, DayOfWeek.Sunday);
            TimeZoneInfo.TransitionTime end = TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 3, 0, 0), 10, 5, DayOfWeek.Sunday);
            TimeZoneInfo.AdjustmentRule rule = TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(new DateTime(2000, 1, 1), new DateTime(2099, 12, 31), TimeSpan.FromHours(1), start, end);
            return TimeZoneInfo.CreateCustomTimeZone("Contoso Central", TimeSpan.FromHours(1), "Contoso Central", "Contoso Central", "Contoso Central Summer", new TimeZoneInfo.AdjustmentRule[] { rule });
        }

        static string Ime(string text, string date, string time)
        {
            return "<![LOG[" + text + "]LOG]!><time=\"" + time + "\" date=\"" + date + "\" component=\"IntuneManagementExtension\" context=\"\" type=\"1\" thread=\"5\" file=\"\">\r\n";
        }

        static List<LogLine> ParseAll(string text, TimeZoneInfo zone)
        {
            int ln = 0, used;
            return CmLog.Parse(text, "IntuneManagementExtension.log", ref ln, true, zone, out used);
        }

        static DateTime U(int month, int day, int h, int m)
        {
            return new DateTime(2026, month, day, h, m, 0, DateTimeKind.Utc);
        }

        static void ClockGoesForward()
        {
            TimeZoneInfo z = Cet();
            // 29 March 2026: 02:00 becomes 03:00. A time in the skipped hour is read with the offset from before.
            DateTime? t = CmLog.Time("03-29-2026", "02:30:00.0000000", z);
            T.Eq((DateTime?)U(3, 29, 1, 30), t, "a time in the skipped hour gets the winter offset");
            T.Eq((DateTime?)U(3, 29, 0, 59), CmLog.Time("03-29-2026", "01:59:00.0000000", z), "before the change");
            T.Eq((DateTime?)U(3, 29, 1, 1), CmLog.Time("03-29-2026", "03:01:00.0000000", z), "after the change");
        }

        static void ClockGoesBack()
        {
            TimeZoneInfo z = Cet();
            // 25 October 2026: 03:00 summer time becomes 02:00 winter time, so 02:00 to 03:00 happens twice.
            string text = Ime("Before", "10-25-2026", "01:58:00.0000000")
                + Ime("First time round", "10-25-2026", "02:50:00.0000000")
                + Ime("Second time round", "10-25-2026", "02:10:00.0000000")
                + Ime("After", "10-25-2026", "03:05:00.0000000");
            List<LogLine> l = ParseAll(text, z);
            T.Eq(4, l.Count, "four records");
            if (l.Count == 4)
            {
                T.Eq((DateTime?)U(10, 24, 23, 58), l[0].Utc, "before the change");
                T.Eq((DateTime?)U(10, 25, 0, 50), l[1].Utc, "first time round is summer time");
                T.Eq((DateTime?)U(10, 25, 1, 10), l[2].Utc, "second time round is winter time");
                T.Eq((DateTime?)U(10, 25, 2, 5), l[3].Utc, "after the change");
                bool forward = true;
                for (int i = 1; i < l.Count; i++) if (l[i].Utc < l[i - 1].Utc) forward = false;
                T.Check(forward, "the times go forward through the change");
            }
            // A few seconds back, as when two threads write at once, is still the first time round.
            List<LogLine> m = ParseAll(Ime("Before", "10-25-2026", "01:59:00.0000000") + Ime("A", "10-25-2026", "02:30:05.0000000") + Ime("B", "10-25-2026", "02:30:01.0000000"), z);
            T.Eq((DateTime?)U(10, 25, 0, 30).AddSeconds(1), m.Count == 3 ? m[2].Utc : null, "records slightly out of order stay in summer time");

            // The same over two reads of a followed log.
            string dir = TempDir();
            string path = Path.Combine(dir, "IntuneManagementExtension.log");
            File.WriteAllText(path, Ime("Before", "10-25-2026", "01:58:00.0000000") + Ime("First time round", "10-25-2026", "02:50:00.0000000"));
            LogTail tail = new LogTail(path);
            tail.Zone = z;
            List<LogLine> a = tail.Read();
            File.AppendAllText(path, Ime("Second time round", "10-25-2026", "02:10:00.0000000"));
            List<LogLine> b = tail.Read();
            T.Eq((DateTime?)U(10, 25, 0, 50), a.Count == 2 ? a[1].Utc : null, "followed log: first time round");
            T.Eq((DateTime?)U(10, 25, 1, 10), b.Count == 1 ? b[0].Utc : null, "followed log: second time round, from the record of the read before");
            Directory.Delete(dir, true);
        }

        static void CutRecords()
        {
            TimeZoneInfo utc = TimeZoneInfo.Utc;
            // A record cut off by a restart, and the task sequence writing on after it.
            string text = "<![LOG[Start executing an instruction. Instruction name: Apply Op\r\n"
                + Ime("Successfully completed the action (Format Disk) with the exit win32 code 0", "11-11-2026", "10:00:00.000+000");
            List<LogLine> l = ParseAll(text, utc);
            T.Eq(2, l.Count, "a cut record does not swallow the next one");
            if (l.Count == 2)
            {
                T.Check(l[0].Cut && l[0].Text.StartsWith("Start executing", StringComparison.Ordinal), "the cut record keeps its text");
                T.Eq("Successfully completed the action (Format Disk) with the exit win32 code 0", l[1].Text, "the next record is whole");
                T.Eq((DateTime?)T0, l[1].Utc, "the next record has its time");
                T.Eq(2, l[1].LineNo, "line number of the next record");
            }
            // NUL characters where a write was lost, with the next record on the same line.
            string nul = Ime("Before the power went", "11-11-2026", "09:59:00.000+000") + "<![LOG[half a rec" + new string('\0', 300)
                + Ime("After the restart", "11-11-2026", "10:00:00.000+000") + new string('\0', 50) + Ime("And on", "11-11-2026", "10:00:01.000+000");
            List<LogLine> m = ParseAll(nul, utc);
            T.Eq(4, m.Count, "records around NUL characters");
            if (m.Count == 4)
            {
                T.Eq("half a rec", m[1].Text, "the cut record without its NUL characters");
                T.Eq("After the restart", m[2].Text, "the record after the NUL characters");
                T.Eq((DateTime?)T0, m[2].Utc, "its time");
                T.Eq("And on", m[3].Text, "a record after NUL characters at the start of a line");
            }
            // While the log is followed, a cut record is let go as soon as the next record starts.
            int ln = 0, used;
            string open = "<![LOG[cut\n<![LOG[still being writ";
            List<LogLine> p = CmLog.Parse(open, "smsts.log", ref ln, false, utc, out used);
            T.Eq(1, p.Count, "the cut record is read, the record being written waits");
            T.Eq(open.IndexOf("<![LOG[still", StringComparison.Ordinal), used, "reading stops at the record being written");
            // A sample smsts.log after a hard reset through the smsts parser: the step after it is still read.
            SmstsParser sp = new SmstsParser();
            List<Obs> obs = new List<Obs>();
            foreach (LogLine x in ParseAll("<![LOG[Start executing an instruction. Instruction name: Format Disk. Instruction pointer: 1]LOG]!><time=\"09:00:00.000+000\" date=\"11-11-2026\" component=\"TSManager\" context=\"\" type=\"1\" thread=\"1\" file=\"\">\r\n<![LOG[Executing comm" + new string('\0', 64) + "\r\n"
                + Ime("Successfully completed the action (Format Disk) with the exit win32 code 0", "11-11-2026", "10:00:00.000+000"), utc)) sp.Read(x, obs);
            Session s = new Session();
            new Tracker(s).ApplyAll(obs);
            Item step = s.Find("ts:1:Format Disk");
            T.Check(step != null && step.State == State.Succeeded, "the step after a cut record is done");
        }

        static string TempDir()
        {
            string d = Path.Combine(Path.GetTempPath(), "tv-parse-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(d);
            return d;
        }

        static string Lines(string prefix, int count, int fromSecond)
        {
            StringBuilder b = new StringBuilder();
            for (int i = 0; i < count; i++) b.Append(Ime(prefix + " " + i, "11-11-2026", "10:00:" + (fromSecond + i).ToString("00", CultureInfo.InvariantCulture) + ".0000000"));
            return b.ToString();
        }

        static void RolledOver()
        {
            string dir = TempDir();
            string path = Path.Combine(dir, "IntuneManagementExtension.log");
            File.WriteAllText(path, Lines("old", 3, 0));
            LogTail tail = new LogTail(path);
            tail.Zone = TimeZoneInfo.Utc;
            T.Eq(3, tail.Read().Count, "first read of the log");
            // Written after the last read, then the log is renamed and a new, longer one started under its name.
            File.AppendAllText(path, Lines("late", 2, 3));
            File.Move(path, Path.Combine(dir, "IntuneManagementExtension-20261111-100005.log"));
            File.WriteAllText(path, Lines("new", 9, 10));
            List<LogLine> l = tail.Read();
            List<string> texts = new List<string>();
            foreach (LogLine x in l) texts.Add(x.Text);
            T.Eq("late 0|late 1|new 0|new 1|new 2|new 3|new 4|new 5|new 6|new 7|new 8", string.Join("|", texts.ToArray()), "rolled over: the rest of the old log, then the new log from its start");
            bool timed = true;
            foreach (LogLine x in l) if (!x.Utc.HasValue) timed = false;
            T.Check(timed, "no record read from the middle of the new log");
            T.Check(l.Count > 0 && l[0].File.EndsWith("IntuneManagementExtension-20261111-100005.log", StringComparison.Ordinal), "the late lines name the copy they are in");
            File.AppendAllText(path, Lines("next", 1, 30));
            T.Eq(1, tail.Read().Count, "the new log is followed on");
            T.Eq(0, tail.Read().Count, "nothing new");

            // Rolled over to a copy that is not in the folder: the new log is still read from its start.
            string p2 = Path.Combine(dir, "AppWorkload.log");
            File.WriteAllText(p2, Lines("a", 2, 0));
            LogTail t2 = new LogTail(p2);
            t2.Zone = TimeZoneInfo.Utc;
            t2.Read();
            File.Delete(p2);
            File.WriteAllText(p2, Lines("b", 6, 10));
            List<LogLine> l2 = t2.Read();
            T.Eq(6, l2.Count, "a new log in place of the old one is read from its start");
            T.Eq("b 0", l2.Count > 0 ? l2[0].Text : null, "its first record");
            Directory.Delete(dir, true);
        }

        static void RollOrder()
        {
            string dir = TempDir();
            DateTime same = new DateTime(2026, 11, 12, 8, 0, 0, DateTimeKind.Utc);
            string[] names = { "AppEnforce.log", "IntuneManagementExtension.log", "IntuneManagementExtension-20261111-170000.log", "AppEnforce.lo_", "IntuneManagementExtension-20261110-090000.log", "smsts.log" };
            List<FileInfo> files = new List<FileInfo>();
            foreach (string nm in names)
            {
                string p = Path.Combine(dir, nm);
                File.WriteAllText(p, "x");
                File.SetLastWriteTimeUtc(p, same);
                files.Add(new FileInfo(p));
            }
            CmLog.SortRolled(files);
            List<string> got = new List<string>();
            foreach (FileInfo f in files) got.Add(f.Name);
            T.Eq("AppEnforce.lo_|IntuneManagementExtension-20261110-090000.log|IntuneManagementExtension-20261111-170000.log|AppEnforce.log|IntuneManagementExtension.log|smsts.log", string.Join("|", got.ToArray()),
                "copies with the same write time, as from a zip, are read oldest first by their names");

            // Through the folder reader: the app state from the current log is the last word, not the rolled copy's.
            string id = "5b0e2c71-8d4a-4e3f-9a61-7c2d0b9e4f18";
            File.Delete(Path.Combine(dir, "AppEnforce.log"));
            File.Delete(Path.Combine(dir, "AppEnforce.lo_"));
            File.Delete(Path.Combine(dir, "smsts.log"));
            File.WriteAllText(Path.Combine(dir, "IntuneManagementExtension-20261110-090000.log"), Ime("[Win32App] Starting content download for app with id: " + id + ".", "11-10-2026", "09:00:00.000+000"));
            File.WriteAllText(Path.Combine(dir, "IntuneManagementExtension-20261111-170000.log"), Ime("[Win32App] Launch Win32AppInstaller in machine session for app with id: " + id + ".", "11-11-2026", "16:00:00.000+000"));
            File.WriteAllText(Path.Combine(dir, "IntuneManagementExtension.log"), Ime("[Win32App][ReportingManager] Execution state for app with id: " + id + " has been updated. Report delta: {\"EnforcementState\":\"InProgress -> Success\"}", "11-12-2026", "07:00:00.000+000"));
            foreach (string f in Directory.GetFiles(dir)) File.SetLastWriteTimeUtc(f, same);
            Batch b = FolderReader.Read(dir, TimeZoneInfo.Utc);
            Session s = new Session();
            new Tracker(s).ApplyAll(b.Obs);
            Item i = s.Find(IntuneKeys.App(id));
            T.Check(i != null && i.State == State.Succeeded, "folder with rolled copies: the app is done");
            Directory.Delete(dir, true);
        }

        static LogLine L(string text)
        {
            LogLine l = new LogLine();
            l.Text = text;
            l.Utc = T0.AddSeconds(++n);
            l.File = "x.log";
            l.LineNo = n;
            l.Thread = "7";
            return l;
        }

        static Session Feed(LogParser p, params string[] lines)
        {
            List<Obs> o = new List<Obs>();
            foreach (string s in lines) p.Read(L(s), o);
            Session ses = new Session();
            new Tracker(ses).ApplyAll(o);
            return ses;
        }

        static string Delta(string id, string json)
        {
            return "[Win32App][ReportingManager] Execution state for app with id: " + id + " has been updated. Report delta: " + json;
        }

        static void ImeNumbers()
        {
            string id = "0c9e7a15-3f2b-4d8e-b6a1-9e4c2d7f0b33";
            Session s = Feed(new ImeLogParser("IntuneManagementExtension"),
                Delta(id, "{\"ApplicabilityState\":{\"OldValue\":null,\"NewValue\":0},\"EnforcementState\":{\"OldValue\":2000,\"NewValue\":1000}}"));
            Item i = s.Find(IntuneKeys.App(id));
            T.Check(i != null && i.State == State.Succeeded, "applicability 0 and enforcement 1000 as numbers: installed, not not applicable");

            string id2 = "7d1f3b80-6e2a-4c9d-8b57-1a0e9c4d2f66";
            Session s2 = Feed(new ImeLogParser("IntuneManagementExtension"), Delta(id2, "{\"ApplicabilityState\":{\"OldValue\":null,\"NewValue\":1007}}"));
            Item i2 = s2.Find(IntuneKeys.App(id2));
            T.Check(i2 != null && i2.State == State.NotApplicable, "applicability 1007: not applicable");
            bool named = false;
            if (i2 != null) foreach (TEvent e in i2.Events) if (e.Text.IndexOf("registry requirement rule not met", StringComparison.OrdinalIgnoreCase) >= 0) named = true;
            T.Check(named, "the number is said by its name");

            string id3 = "2e6a9d04-1b7c-4f3e-a8d2-5c0b7e1f9a44";
            Session s3 = Feed(new ImeLogParser("IntuneManagementExtension"),
                Delta(id3, "{\"EnforcementState\":{\"OldValue\":1000,\"NewValue\":2009}}"),
                Delta(id3, "{\"EnforcementState\":{\"OldValue\":2009,\"NewValue\":5000},\"ErrorCode\":{\"OldValue\":0,\"NewValue\":-2147024891}}"));
            Item i3 = s3.Find(IntuneKeys.App(id3));
            T.Check(i3 != null && i3.State == State.Failed, "enforcement 5000: failed");
            T.Eq((long?)(-2147024891), i3 != null ? i3.ExitCode : null, "its error code");

            string id4 = "9a3c5e17-4d0b-4b2a-9f68-3e1d7c0a5b29";
            Session s4 = Feed(new ImeLogParser("IntuneManagementExtension"), Delta(id4, "{\"EnforcementState\":{\"OldValue\":2000,\"NewValue\":2008}}"));
            Item i4 = s4.Find(IntuneKeys.App(id4));
            T.Check(i4 != null && i4.Reboot, "enforcement 2008: needs a restart");
            // The words the IME writes today still read as before.
            Session s5 = Feed(new ImeLogParser("IntuneManagementExtension"), Delta(id4, "{\"ApplicabilityState\":{\"OldValue\":null,\"NewValue\":\"Applicable\"},\"EnforcementState\":{\"OldValue\":\"InProgress\",\"NewValue\":\"Success\"}}"));
            Item i5 = s5.Find(IntuneKeys.App(id4));
            T.Check(i5 != null && i5.State == State.Succeeded, "words: installed");
        }

        static void Supersedence()
        {
            bool failed;
            T.Eq(ImeCollector.Replaced, ImeCollector.AppStatus(0, 2, 2, 1016, 0, out failed), "1016 not installed: removed by supersedence");
            T.Check(!failed, "removed by supersedence is no failure");
            T.Eq(ImeCollector.Replaced, ImeCollector.AppStatus(0, 2, 2, 6011, 0, out failed), "6011: a superseding app is already there");
            T.Eq(ImeCollector.Replaced, ImeCollector.AppStatus(0, 2, 2, 1014, 0, out failed), "1014 not installed: a superseding app is detected");
            T.Eq(ImeCollector.Replaced, ImeCollector.AppStatus(null, null, null, 1016, 0, out failed), "1016 without a compliance state");
            T.Eq("Installed", ImeCollector.AppStatus(0, 1, 2, 1000, 0, out failed), "an installed app stays installed");
            T.Eq("Superseded app uninstall failed", ImeCollector.AppStatus(0, 2, 2, 6009, 0, out failed), "6009 stays a failure");
            T.Check(failed, "6009 failed");
            bool reboot;
            T.Eq((State?)State.Skipped, Win32AppWatch.Map(ImeCollector.Replaced, false, out reboot), "a replaced app does not wait forever");
            T.Eq((State?)State.Pending, Win32AppWatch.Map("Not attempted", false, out reboot), "not attempted still waits");

            // The same from a sample of the IME registry: the old app no longer counts as waiting.
            MemoryRegistry reg = new MemoryRegistry();
            string id = "4f2a8c61-0e9d-4b7a-a3c5-8d1e6f0b2c97";
            string key = @"HKLM\SOFTWARE\Microsoft\IntuneManagementExtension\Win32Apps\00000000-0000-0000-0000-000000000000\" + id + "_1";
            reg.Set(key, "ComplianceStateMessage", "REG_SZ", "{\"Applicability\":0,\"ComplianceState\":2,\"DesiredState\":2,\"ErrorCode\":0}");
            reg.Set(key, "EnforcementStateMessage", "REG_SZ", "{\"EnforcementState\":1016,\"ErrorCode\":0}");
            reg.Set(key, "Intent", "REG_DWORD", "3");
            List<Obs> obs = new Win32AppWatch().Read(reg, T0);
            T.Check(obs.Count == 1 && obs[0].State == State.Skipped, "IME registry sample: replaced by a newer app");
        }

        static void StoreApps()
        {
            string store = "6e1b9d30-2a7c-4f5e-8c1d-0b3a9e7f4d52", win32 = "1d8f4a27-9c3e-4b6d-a0f5-7e2c1b9d3a68";
            Session s = Feed(new ImeLogParser("IntuneManagementExtension"),
                "[Win32App] Get policies = [{\"Id\":\"" + store + "\",\"Name\":\"Northwind Notes\",\"Version\":1,\"Intent\":3,\"TargetType\":2,\"InstallerData\":\"{\\\"PackageIdentifier\\\":\\\"9NBLGGH4R32N\\\",\\\"SourceName\\\":\\\"msstore\\\"}\"},{\"Id\":\"" + win32 + "\",\"Name\":\"Contoso VPN\",\"Version\":1,\"Intent\":3,\"TargetType\":2,\"DetectionRule\":\"[]\"}]",
                "[Win32App] Starting content download for app with id: " + store + ".",
                "[Win32App] Starting content download for app with id: " + win32 + ".");
            Item a = s.Find(IntuneKeys.App(store)), b = s.Find(IntuneKeys.App(win32));
            T.Eq(Kinds.StoreApp, a != null ? a.Kind : null, "a policy with a WinGet package is a Store app");
            T.Eq(Kinds.Win32App, b != null ? b.Kind : null, "a Win32 app stays a Win32 app");

            string other = "3b7e0c94-5f1d-4a2b-9e86-2c4d8a1f0e73";
            Session s2 = Feed(new ImeLogParser("IntuneManagementExtension"),
                "[Win32App][WinGetApp][WinGetAppExecutionExecutor] Starting execution for app with id: " + other + ".");
            Item c = s2.Find(IntuneKeys.App(other));
            T.Eq(Kinds.StoreApp, c != null ? c.Kind : null, "a WinGet line marks a Store app");

            // The ESP tracks it as a Win32 app first; the log says what it is.
            Session ses = new Session();
            Tracker t = new Tracker(ses);
            Obs esp = new Obs();
            esp.TimeUtc = T0;
            esp.ItemKey = IntuneKeys.App(other);
            esp.ItemKind = Kinds.Win32App;
            esp.PhaseKey = Phases.DeviceSetup;
            esp.State = State.Installing;
            List<Obs> first = new List<Obs>();
            first.Add(esp);
            t.ApplyAll(first);
            List<Obs> more = new List<Obs>();
            new ImeLogParser("IntuneManagementExtension").Read(L("[Win32App][WinGetApp][WinGetAppExecutionExecutor] Starting execution for app with id: " + other + "."), more);
            t.ApplyAll(more);
            Item d = ses.Find(IntuneKeys.App(other));
            T.Eq(Kinds.StoreApp, d != null ? d.Kind : null, "a Win32 app from the ESP becomes a Store app from the log");
        }

        static void TaskSequence()
        {
            Session s = Feed(new SmstsParser(),
                "Start executing an instruction. Instruction name: Install Fabrikam Agent. Instruction pointer: 12",
                "Failed to run the action: Install Fabrikam Agent. Unspecified error (Error: 80004005; Source: Windows)",
                "The execution engine ignored the failure of the action (Install Fabrikam Agent) and continues execution",
                "The group (Laptops only) has been skipped because the condition is evaluated to be false",
                "The action (Install Dock Drivers) has been skipped because the condition is evaluated to be false",
                "Start executing an instruction. Instruction name: Apply Operating System. Instruction pointer: 14",
                "Failed to run the last action: Apply Operating System. Execution of task sequence failed.");
            Item agent = s.Find("ts:12:Install Fabrikam Agent");
            T.Eq("Yes", agent != null ? agent.Get("Continue on error") : null, "the step that failed with Continue on error is marked so");
            T.Check(agent != null && agent.State == State.Failed, "it is still shown as failed");
            Item g = s.Find("ts:group:Laptops only");
            T.Check(g != null && g.State == State.Skipped, "a group skipped by its condition");
            Item dock = s.Find("ts:Install Dock Drivers");
            T.Check(dock != null && dock.State == State.Skipped, "a step skipped by its condition");
            Item os = s.Find("ts:14:Apply Operating System");
            T.Check(os != null && os.State == State.Failed, "the last action failed");
            T.Check((s.GetInfo("Task sequence result") ?? "").StartsWith("Failed", StringComparison.Ordinal), "and the task sequence with it");
        }

        static void LocalizedDates()
        {
            CultureInfo before = Thread.CurrentThread.CurrentCulture;
            try
            {
                // A PC in English reading times from a Danish or German device.
                Thread.CurrentThread.CurrentCulture = new CultureInfo("en-US");
                DateTime nov12 = new DateTime(2026, 11, 12, 14, 5, 33, DateTimeKind.Utc);
                T.Eq((DateTime?)nov12, ImeTime.Parse("12-11-2026 14:05:33"), "Danish date: day first");
                T.Eq((DateTime?)nov12, ImeTime.Parse("12-11-2026 14.05.33"), "Danish date with dotted time");
                T.Eq((DateTime?)nov12, ImeTime.Parse("12.11.2026 14:05:33"), "German date");
                T.Eq((DateTime?)nov12, ImeTime.Parse("12.11.2026 14.05.33"), "dotted date and time");
                T.Eq((DateTime?)nov12, ImeTime.Parse("11/12/2026 14:05:33"), "the IME's own format is month first");
                List<KeyValuePair<DateTime, string>> times = AccountSetup.Times(new string[] { "13-11-2026 08:00:00", "12-11-2026 14:05:33", "S-1-12-1-1-2-3-4" });
                T.Eq(2, times.Count, "ESP key names in Danish date format");
                T.Eq(nov12, times.Count == 2 ? times[0].Key : DateTime.MinValue, "the oldest first, read day first");
                T.Eq(0, AccountSetup.Times(new string[] { "1", "Diagnostics" }).Count, "names that are no dates");
                T.Eq(1, AccountSetup.Times(new string[] { "2026-11-12T14:05:33Z" }).Count, "an ISO name");
            }
            finally { Thread.CurrentThread.CurrentCulture = before; }
        }
    }
}
