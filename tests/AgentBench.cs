namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Globalization;
    using System.IO;
    using System.Text;

    // What one agent cycle costs on a big device: 50 MB of Intune Management Extension logs and 200 apps.
    // tests/run.sh bench. Not part of the normal run; the budgets that guard it are in AgentCadenceTests.
    public static class AgentBench
    {
        public const int Apps = 200;

        public static string Guid(int i)
        {
            return "3f0c" + i.ToString("x4", CultureInfo.InvariantCulture) + "-1a2b-4c3d-8e9f-" + (100000000000L + i).ToString(CultureInfo.InvariantCulture);
        }

        static string Cm(string text, DateTime local, string comp)
        {
            return "<![LOG[" + text + "]LOG]!><time=\"" + local.ToString("HH:mm:ss.fffffff", CultureInfo.InvariantCulture) + "\" date=\""
                + local.ToString("M-d-yyyy", CultureInfo.InvariantCulture) + "\" component=\"" + comp + "\" context=\"\" type=\"1\" thread=\"14\" file=\"\">\r\n";
        }

        static string Policies()
        {
            StringBuilder b = new StringBuilder("[Win32App] Get policies = [");
            for (int i = 0; i < Apps; i++)
            {
                if (i > 0) b.Append(',');
                b.Append("{\"Id\":\"").Append(Guid(i)).Append("\",\"Name\":\"Contoso App ").Append(i).Append("\",\"Version\":3,\"Intent\":3,\"TargetType\":1,\"InstallCommandLine\":\"setup.exe /quiet /norestart\",\"DetectionRule\":\"[{\\\"DetectionType\\\":2,\\\"Path\\\":\\\"C:\\\\\\\\Program Files\\\\\\\\Contoso\\\"}]\"}");
            }
            return b.Append(']').ToString();
        }

        // Writes about megabytes of IME-like log to path, starting at the given local time. Returns the time after it.
        public static DateTime WriteLog(string path, long bytes, DateTime t, int seed)
        {
            string pol = Policies();
            using (StreamWriter w = new StreamWriter(path, false, new UTF8Encoding(false)))
            {
                long n = 0;
                int round = seed;
                while (n < bytes)
                {
                    StringBuilder chunk = new StringBuilder();
                    chunk.Append(Cm(pol, t, "IntuneManagementExtension"));
                    for (int k = 0; k < 20; k++)
                    {
                        int i = (round * 7 + k) % Apps;
                        string id = Guid(i);
                        t = t.AddMilliseconds(350);
                        chunk.Append(Cm("[Win32App][ActionProcessor] App with id: " + id + ", targeted intent: RequiredInstall, and desired state: Present.", t, "AppWorkload"));
                        chunk.Append(Cm("[Win32App][DownloadActionHandler] Starting content download for app with id: " + id, t, "AppWorkload"));
                        chunk.Append(Cm("[StatusService] Downloading app (id = " + id + ", name Contoso App " + i + ") via DO, bytes " + (k * 1000) + "/20000 for user 00000000-0000-0000-0000-000000000000", t, "AppWorkload"));
                        chunk.Append(Cm("[Win32App][WinGetApp][ExecutionActionHandler] Launching Win32AppInstaller for app with id: " + id, t, "AppWorkload"));
                        chunk.Append(Cm("[Win32App] lpExitCode 0 for app with id: " + id, t, "AppWorkload"));
                        chunk.Append(Cm("[Win32App][ReportingManager] Sending status to company portal based on report: {\"ApplicationId\":\"" + id + "\",\"ResultantAppState\":1,\"ReportingImpact\":{\"DesiredState\":3},\"WriteableToStorage\":true,\"CanGenerateComplianceState\":true,\"ComplianceStateMessage\":{\"Applicability\":0,\"ComplianceState\":1,\"DesiredState\":2,\"ErrorCode\":0},\"EnforcementStateMessage\":{\"EnforcementState\":1000,\"ErrorCode\":0}}", t, "AppWorkload"));
                        chunk.Append(Cm("[Win32App][ReportingManager] Delta: \"EnforcementState\":{\"OldValue\":\"InProgress\",\"NewValue\":\"Success\"} for app with id: " + id, t, "AppWorkload"));
                        chunk.Append(Cm("[Win32App][ActionProcessor] Detection running for app with id: " + id + " detection state: Detected", t, "AppWorkload"));
                    }
                    w.Write(chunk.ToString());
                    n += chunk.Length;
                    round++;
                }
            }
            return t;
        }

        // The IME folder of a big customer: the live log, rolled-over copies and AppWorkload.log, about total bytes in all.
        public static string MakeImeFolder(long total)
        {
            string dir = Path.Combine(Path.GetTempPath(), "tv-bench-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            DateTime t = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Unspecified);
            long part = total / 5;
            t = WriteLog(Path.Combine(dir, "IntuneManagementExtension-20261201-080000.log"), part, t, 1);
            t = WriteLog(Path.Combine(dir, "IntuneManagementExtension-20261201-083000.log"), part, t, 2);
            t = WriteLog(Path.Combine(dir, "AppWorkload-20261201-083000.log"), part, t, 3);
            t = WriteLog(Path.Combine(dir, "IntuneManagementExtension.log"), part, t, 4);
            WriteLog(Path.Combine(dir, "AppWorkload.log"), part, t, 5);
            return dir;
        }

        public static void Append(string path, int records, DateTime t)
        {
            StringBuilder b = new StringBuilder();
            for (int k = 0; k < records; k++)
                b.Append(Cm("[Win32App][ActionProcessor] App with id: " + Guid(k % Apps) + ", (id = " + Guid(k % Apps) + ", name Contoso App " + (k % Apps) + " v2) targeted intent: RequiredInstall.", t.AddSeconds(k), "AppWorkload"));
            using (FileStream f = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
            {
                byte[] d = Encoding.UTF8.GetBytes(b.ToString());
                f.Write(d, 0, d.Length);
            }
        }

        // A session like a big deployment: every line of the folder read through the IME parser into a tracker.
        public static Session BigSession(string dir)
        {
            Session s = new Session();
            s.Mode = Modes.Live;
            s.AppVersion = "2.2.1";
            s.Computer = "CONTOSO-BENCH";
            Tracker tr = new Tracker(s);
            foreach (string f in Directory.GetFiles(dir, "*.log"))
            {
                LogParser p = LogParser.For(CmLog.BaseName(f));
                if (p == null) continue;
                List<Obs> obs = new List<Obs>();
                foreach (LogLine l in LogTail.ReadAll(f, TimeZoneInfo.Utc)) LogParser.Safe(p, l, obs);
                tr.ApplyAll(obs);
            }
            tr.AddNames(ImeLogParser.NamesFromFolder(dir));
            return s;
        }

        public static bool Same(Dictionary<string, string> a, Dictionary<string, string> b)
        {
            if (a.Count != b.Count) return false;
            foreach (KeyValuePair<string, string> kv in a)
            {
                string v;
                if (!b.TryGetValue(kv.Key, out v) || v != kv.Value) return false;
            }
            return true;
        }

        static double Ms(Stopwatch w)
        {
            return w.Elapsed.TotalMilliseconds;
        }

        static string F(double ms)
        {
            return ms.ToString("0.0", CultureInfo.InvariantCulture) + " ms";
        }

        // Times one action: the best and the mean of n runs.
        public static double Time(string what, int n, Action a)
        {
            double best = double.MaxValue, sum = 0;
            for (int i = 0; i < n; i++)
            {
                Stopwatch w = Stopwatch.StartNew();
                a();
                w.Stop();
                best = Math.Min(best, Ms(w));
                sum += Ms(w);
            }
            if (what != null) Console.WriteLine("  " + what.PadRight(58) + " best " + F(best).PadLeft(11) + "   mean " + F(sum / n).PadLeft(11));
            return best;
        }

        public static void Run()
        {
            Console.WriteLine("Agent bench: 50 MB of IME logs, " + Apps + " apps");
            string dir = MakeImeFolder(50L * 1024 * 1024);
            try
            {
                long size = 0;
                foreach (string f in Directory.GetFiles(dir)) size += new FileInfo(f).Length;
                Console.WriteLine("  folder " + (size / 1024 / 1024) + " MB in " + Directory.GetFiles(dir).Length + " files");
                string live = Path.Combine(dir, "IntuneManagementExtension.log");

                // Names: what LiveCollector does every 30 seconds.
                Time("ImeLogParser.NamesFromFolder (unchanged folder)", 3, delegate { ImeLogParser.NamesFromFolder(dir); });
                ImeNames names = new ImeNames(dir);
                Time("ImeNames.Read first read", 1, delegate { names.Read(); });
                Append(live, 50, DateTime.Now);
                Time("ImeLogParser.NamesFromFolder after 50 new lines", 1, delegate { ImeLogParser.NamesFromFolder(dir); });
                long before = names.BytesRead;
                Time("ImeNames.Read after 50 new lines", 1, delegate { names.Read(); });
                Console.WriteLine("    read " + (names.BytesRead - before) + " bytes; same names as NamesFromFolder: " + Same(names.Read(), ImeLogParser.NamesFromFolder(dir)));
                Time("ImeNames.Read unchanged", 3, delegate { names.Read(); });

                // Log tails: the first read and one new record.
                LogTail tail = new LogTail(live);
                LogParser parser = LogParser.For("IntuneManagementExtension");
                Time("LogTail first read of the live log + parse", 1, delegate { List<Obs> o = new List<Obs>(); foreach (LogLine l in tail.Read()) LogParser.Safe(parser, l, o); });
                Append(live, 5, DateTime.Now);
                Time("LogTail read of 5 new records + parse", 1, delegate { List<Obs> o = new List<Obs>(); foreach (LogLine l in tail.Read()) LogParser.Safe(parser, l, o); });
                Time("LogTail read, nothing new", 5, delegate { tail.Read(); });

                Session s = BigSession(dir);
                Console.WriteLine("  session: " + s.Items.Count + " items, " + s.Events.Count + " events");
                DateTime now = DateTime.UtcNow;
                Time("Finder.Run (every read in the agent)", 3, delegate { Finder.Run(s, now, true); });
                Time("AgentData.Signature", 5, delegate { AgentData.Signature(s); });
                Time("AgentData.Summary", 5, delegate { AgentData.Summary(s, now, false); });
                Time("Session.ToJson", 3, delegate { s.ToJson(); });
                Time("Secrets.MaskedCopy", 3, delegate { Secrets.MaskedCopy(s); });
                string js = s.ToJson();
                Time("Session.FromJson", 3, delegate { Session.FromJson(js); });
                Session cl = Session.FromJson(js);
                Time("Secrets.MaskSession", 3, delegate { Secrets.MaskSession(cl); });
                Session m = Secrets.MaskedCopy(s);
                byte[] packed = null;
                Time("AgentData.Pack (ToJson + gzip) of the masked copy", 3, delegate { packed = AgentData.Pack(m); });
                Console.WriteLine("  packed session: " + (packed.Length / 1024) + " KB, json " + (Encoding.UTF8.GetByteCount(m.ToJson()) / 1024) + " KB");
                Time("upload body as built today (MaskedCopy + Pack)", 3, delegate { AgentData.Pack(Secrets.MaskedCopy(s)); });

                string store = Path.Combine(dir, "store");
                Directory.CreateDirectory(store);
                FolderStore fs = new FolderStore(store);
                AgentOptions o2 = new AgentOptions();
                Agent a = new Agent(fs, "bench", now);
                a.Cycle(s, now, o2, true);
                int k = 0;
                Time("Agent.Cycle, nothing changed", 20, delegate { a.Cycle(s, now.AddSeconds(++k * 0.01), o2, false); });
                k = 0;
                Time("Agent.Cycle, forced upload", 3, delegate { a.Cycle(s, now.AddSeconds(++k * 100), o2, true); });
            }
            finally { try { Directory.Delete(dir, true); } catch (Exception) { } }
        }
    }
}
