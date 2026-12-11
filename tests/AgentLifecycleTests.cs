namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Security.AccessControl;
    using System.Security.Cryptography;

    // The agent from install to removal: update rollback, removal, permissions, ARM64 paths, the install scripts.
    public static class AgentLifecycleTests
    {
        public static void Run()
        {
            Paths();
            Removal();
            Permissions();
            TaskDefinition();
            ApplyRollback();
            WatchFiles();
            FailedVersion();
            LiveOwner();
            Scripts();
            Uninstall();
            Overlap();
        }

        static string TempDir()
        {
            string d = Path.Combine(Path.GetTempPath(), "tv-life-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(d);
            return d;
        }

        static void Paths()
        {
            T.Eq(@"C:\Program Files", AgentFiles.ProgramFilesFor(@"C:\Program Files", @"C:\Program Files (x86)"), "ARM64: a 32-bit process still uses the 64-bit Program Files");
            T.Eq(@"C:\Program Files", AgentFiles.ProgramFilesFor(null, @"C:\Program Files"), "ARM64: without ProgramW6432 the usual folder");
            T.Eq(@"C:\Program Files", AgentFiles.ProgramFilesFor("  ", @"C:\Program Files"), "ARM64: an empty ProgramW6432 is not used");
            T.Check(Agent.InstallDir.EndsWith("TrackVice Agent"), "ARM64: the install folder keeps its name");
            T.Check(Agent.WinPeText.Contains("/agent /ts"), "WinPE: the install says to use the task sequence agent");
        }

        sealed class FakeFiles : IAgentFileOps
        {
            public readonly HashSet<string> Dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public readonly List<string> All = new List<string>();
            public readonly HashSet<string> InUse = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public readonly HashSet<string> Links = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public readonly List<string> AtRestart = new List<string>();
            public bool RenameWorks = true;

            public bool DirExists(string path) { return Dirs.Contains(path); }
            public bool IsLink(string path) { return Links.Contains(path); }
            public List<string> Files(string dir)
            {
                List<string> l = new List<string>();
                foreach (string f in All) if (string.Equals(Path.GetDirectoryName(f), dir, StringComparison.OrdinalIgnoreCase)) l.Add(f);
                return l;
            }
            public bool TryDelete(string file)
            {
                if (InUse.Contains(file)) return false;
                All.Remove(file);
                return true;
            }
            public bool TryDeleteDir(string dir)
            {
                foreach (string f in All) if (f.StartsWith(dir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return false;
                foreach (string d in Dirs) if (d.StartsWith(dir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return false;
                Dirs.Remove(dir);
                return true;
            }
            public bool TryRename(string from, string to)
            {
                if (!RenameWorks) return false;
                All.Remove(from);
                All.Add(to);
                InUse.Add(to);
                return true;
            }
            public void DeleteAtRestart(string path) { AtRestart.Add(path); }
        }

        static FakeFiles Installed(string dir)
        {
            FakeFiles f = new FakeFiles();
            f.Dirs.Add(dir);
            foreach (string n in new string[] { "TrackVice.exe", "agent.log", "alerts.txt", "diagnostics.txt", "mdm-pack.txt", AgentUpdate.SeenFile, AgentUpdate.StartedFile, "TrackVice.exe.old" })
                f.All.Add(Path.Combine(dir, n));
            string stage = Path.Combine(dir, AgentUpdate.StageFolder);
            f.Dirs.Add(stage);
            f.All.Add(Path.Combine(stage, "TrackVice-2.9.1.exe"));
            return f;
        }

        static void Removal()
        {
            string dir = Path.Combine("pf", "TrackVice Agent");

            FakeFiles idle = Installed(dir);
            List<string> later = AgentFiles.Remove(idle, dir);
            T.Eq(0, idle.All.Count, "removal: every file of the agent is deleted");
            T.Check(!idle.Dirs.Contains(dir) && later.Count == 0 && idle.AtRestart.Count == 0, "removal: the folder goes too, nothing waits for a restart");

            FakeFiles running = Installed(dir);
            string exe = Path.Combine(dir, "TrackVice.exe");
            running.InUse.Add(exe);
            later = AgentFiles.Remove(running, dir);
            T.Check(!running.All.Contains(exe), "removal: a running TrackVice.exe is renamed, so a new install does not find it");
            T.Check(running.All.Count == 1 && Path.GetFileName(running.All[0]).StartsWith("TrackVice.exe" + AgentFiles.DeleteMark), "removal: only the renamed exe is left");
            T.Check(running.AtRestart.Count == 2 && running.AtRestart[0] == running.All[0] && running.AtRestart[1] == dir, "removal: the renamed exe and then the folder are deleted at the restart");

            FakeFiles stuck = Installed(dir);
            stuck.InUse.Add(exe);
            stuck.RenameWorks = false;
            AgentFiles.Remove(stuck, dir);
            T.Check(stuck.AtRestart.Contains(exe), "removal: an exe that cannot be renamed is deleted at the restart");

            FakeFiles other = Installed(dir);
            string theirs = Path.Combine(dir, "notes.docx");
            other.All.Add(theirs);
            AgentFiles.Remove(other, dir);
            T.Check(other.All.Count == 1 && other.All[0] == theirs, "removal: a file the agent did not make is left");

            FakeFiles link = Installed(dir);
            link.Links.Add(dir);
            AgentFiles.Remove(link, dir);
            T.Check(link.All.Count == 9, "removal: a folder that is a link is not touched");

            FakeFiles stageLink = Installed(dir);
            stageLink.Links.Add(Path.Combine(dir, AgentUpdate.StageFolder));
            AgentFiles.Remove(stageLink, dir);
            T.Check(stageLink.All.Count == 1 && stageLink.All[0].Contains("TrackVice-2.9.1.exe"), "removal: nothing is deleted through a link in the folder");

            T.Check(AgentFiles.IsOurs("TrackVice.exe") && AgentFiles.IsOurs("AGENT.LOG") && AgentFiles.IsOurs(AgentUpdate.FailedFile), "removal: the agent's own files");
            T.Check(AgentFiles.IsOurs("TrackVice.exe.delete-0123abcd"), "removal: a file renamed by an earlier removal");
            T.Check(!AgentFiles.IsOurs("notes.docx") && !AgentFiles.IsOurs(".delete-x") && !AgentFiles.IsOurs("other.txt.delete-1") && !AgentFiles.IsOurs(""), "removal: nothing else");

            // On a real folder, with the Windows implementation where it works the same.
            string real = TempDir();
            try
            {
                File.WriteAllText(Path.Combine(real, "TrackVice.exe"), "x");
                File.WriteAllText(Path.Combine(real, "agent.log"), "x");
                Directory.CreateDirectory(Path.Combine(real, AgentUpdate.StageFolder));
                File.WriteAllText(Path.Combine(Path.Combine(real, AgentUpdate.StageFolder), "TrackVice-9.9.9.exe"), "x");
                AgentFiles.Remove(new WinAgentFileOps(), real);
                T.Check(!Directory.Exists(real), "removal: the real folder is gone");
            }
            finally { if (Directory.Exists(real)) Directory.Delete(real, true); }
        }

        static void NoUserWrite(string sddl, string what)
        {
            RawSecurityDescriptor sd = new RawSecurityDescriptor(sddl);
            bool system = false, admins = false, others = false;
            foreach (GenericAce g in sd.DiscretionaryAcl)
            {
                CommonAce a = g as CommonAce;
                if (a == null) continue;
                string sid = a.SecurityIdentifier.Value;
                if (sid == AclFacts.SystemSid) system = true;
                else if (sid == AclFacts.AdminsSid) admins = true;
                else if (AclFacts.Any(a.AccessMask, AclFacts.FileWriteMask)) others = true;
            }
            T.Check(system && admins, what + ": SYSTEM and administrators have access");
            T.Check(!others, what + ": nobody else may change it");
            T.Check((sd.ControlFlags & ControlFlags.DiscretionaryAclProtected) != 0, what + ": it does not take permissions from its parent");
        }

        static void Permissions()
        {
            NoUserWrite(AgentFiles.FolderSddl, "permissions: the agent folder");
            NoUserWrite(AgentFiles.TaskSddl, "permissions: the task");
            T.Check(AgentFiles.FolderSddl.Contains(";BU)") && AgentFiles.TaskSddl.Contains(";AU)"), "permissions: users may still read");
        }

        static void TaskDefinition()
        {
            string exe = @"C:\Program Files\TrackVice Agent\TrackVice.exe";
            string xml = Agent.TaskXml(exe);
            T.Check(xml.Contains("<SecurityDescriptor>" + AgentFiles.TaskSddl + "</SecurityDescriptor>"), "task: registered with its own permissions");
            T.Check(!Agent.TaskXml(exe, false).Contains("SecurityDescriptor"), "task: the plain definition has none");
            AgentCheck.TaskFacts t = AgentCheck.ParseTask(xml);
            T.Check(t != null && t.Boot && t.Enabled && t.UserId == "S-1-5-18" && t.Command == exe && t.Arguments == "/agent", "task: the check still reads it: SYSTEM, at startup, /agent");

            List<string> written = new List<string>();
            List<string> calls = new List<string>();
            List<string> log = new List<string>();
            int rc = Agent.CreateTask("t.xml", exe, delegate (string x) { written.Add(x); }, delegate (string a) { calls.Add(a); return 0; }, delegate (string s) { log.Add(s); });
            T.Check(rc == 0 && calls.Count == 1 && written.Count == 1 && written[0].Contains("SecurityDescriptor") && log.Count == 0, "task: one try when Windows takes it");

            written.Clear(); calls.Clear();
            rc = Agent.CreateTask("t.xml", exe, delegate (string x) { written.Add(x); }, delegate (string a) { calls.Add(a); return calls.Count == 1 ? 1 : 0; }, delegate (string s) { log.Add(s); });
            T.Check(rc == 0 && calls.Count == 2 && !written[1].Contains("SecurityDescriptor"), "task: refused with its permissions, it is made as before");
            T.Check(log.Count == 1 && log[0].Contains("permissions of its folder"), "task: the log says so");
            T.Check(calls[0].Contains("/Create /TN \"TrackVice Agent\" /XML \"t.xml\" /F") && calls[0] == calls[1], "task: the same command both times");

            rc = Agent.CreateTask("t.xml", exe, delegate (string x) { }, delegate (string a) { return 5; }, null);
            T.Eq(5, rc, "task: when both fail the install says so");
        }

        sealed class WatchOps : IUpdateOps, IUpdateWatch
        {
            public readonly List<string> Did = new List<string>();
            public bool Starts = true;
            public bool Exists(string path) { return true; }
            public string Hash(string path) { return "AB"; }
            public bool WaitForAgentExit(int ms) { Did.Add("wait"); return true; }
            public string StopAgents(string target) { Did.Add("stop"); return null; }
            public void Replace(string source, string target) { Did.Add("replace"); }
            public void Restore(string target) { Did.Add("restore"); }
            public void StartTask() { Did.Add("start"); }
            public void Delete(string path) { Did.Add("delete " + path); }
            public void Sleep(int ms) { }
            public void ClearStarted() { Did.Add("clear"); }
            public bool WaitForStart(int ms) { Did.Add("watch"); return Starts; }
            public void Started(string target) { Did.Add("started"); }
            public void MarkFailed() { Did.Add("failed"); }
        }

        static void ApplyRollback()
        {
            List<string> log = new List<string>();
            Action<string> l = delegate (string s) { log.Add(s); };
            WatchOps ok = new WatchOps();
            T.Eq(0, UpdateApply.Run(ok, "new.exe", "agent.exe", "AB", l), "rollback: a new version that starts");
            T.Eq("wait,replace,delete new.exe,clear,start,watch,started", string.Join(",", ok.Did.ToArray()), "rollback: waits for it, then drops the backup");

            WatchOps bad = new WatchOps();
            bad.Starts = false;
            T.Eq(1, UpdateApply.Run(bad, "new.exe", "agent.exe", "AB", l), "rollback: a new version that does not start");
            T.Eq("wait,replace,delete new.exe,clear,start,watch,stop,restore,failed,start", string.Join(",", bad.Did.ToArray()), "rollback: it is stopped, the earlier one put back, kept as failed, and started");
            T.Check(log.Exists(delegate (string s) { return s.Contains("did not start within") && s.Contains("put back"); }), "rollback: the log says why");
            T.Check(UpdateApply.StartMs >= 60000, "rollback: a slow start after a restart has time");
        }

        static void WatchFiles()
        {
            string dir = TempDir();
            try
            {
                WinUpdateOps ops = new WinUpdateOps(delegate (string a) { return 0; }, dir);
                AgentUpdate.MarkStarted(dir, "2.9.0");
                T.Eq("2.9.0", File.ReadAllText(Path.Combine(dir, AgentUpdate.StartedFile)), "watch: the agent says which version started");
                ops.ClearStarted();
                T.Check(!File.Exists(Path.Combine(dir, AgentUpdate.StartedFile)), "watch: cleared before the task starts");
                T.Check(!ops.WaitForStart(0), "watch: no mark, no start");
                AgentUpdate.MarkStarted(dir, "2.9.1");
                T.Check(ops.WaitForStart(0), "watch: the mark is seen");

                File.WriteAllText(Path.Combine(dir, AgentUpdate.TriedFile), "2.9.1");
                ops.MarkFailed();
                T.Eq("2.9.1", AgentUpdate.ReadFailed(dir), "watch: the version that did not start is kept");
                File.WriteAllText(Path.Combine(dir, AgentUpdate.TriedFile), "not a version");
                File.Delete(Path.Combine(dir, AgentUpdate.FailedFile));
                ops.MarkFailed();
                T.Eq(null, AgentUpdate.ReadFailed(dir), "watch: only a version is kept");
                File.WriteAllText(Path.Combine(dir, AgentUpdate.FailedFile), new string('9', 300));
                T.Eq(null, AgentUpdate.ReadFailed(dir), "watch: a long file is not read");

                string target = Path.Combine(dir, "TrackVice.exe");
                File.WriteAllText(target + ".old", "x");
                File.WriteAllText(target + ".new", "x");
                ops.Started(target);
                T.Check(!File.Exists(target + ".old") && !File.Exists(target + ".new"), "watch: the backup goes once the new version runs");

                T.Check(new WinUpdateOps(delegate (string a) { return 0; }).WaitForStart(0), "watch: without the folder it works as before");
                T.Eq(null, AgentUpdate.ReadFailed(null), "watch: no folder, nothing failed");
            }
            finally { Directory.Delete(dir, true); }
        }

        static void FailedVersion()
        {
            string dir = TempDir();
            RSACryptoServiceProvider key = UpdateKeys.Create();
            try
            {
                string pub = UpdateKeys.PublicKey(key);
                FolderStore st = new FolderStore(Path.Combine(dir, "store"));
                byte[] exe = new byte[3000];
                new Random(7).NextBytes(exe);
                UpdatePublisher.Publish(st, exe, "2.9.1", key, DateTime.UtcNow);

                UpdateCheck r = AgentUpdate.Check(st, pub, "2.9.0", Path.Combine(dir, "s1"), null, "2.9.1");
                T.Check(r.Path == null && r.Why == AgentVersions.NotStarted && r.Kind == UpdateKind.Refused, "failed: the version that did not start is not installed again");
                T.Check(!Directory.Exists(Path.Combine(dir, "s1")), "failed: nor downloaded");
                T.Check(r.Message.Contains("did not start") && r.Message.Contains("newer"), "failed: the log says why and what happens next");

                r = AgentUpdate.Check(st, pub, "2.9.0", Path.Combine(dir, "s2"), null, "2.9.0");
                T.Check(r.Path != null && r.Why == AgentVersions.On, "failed: a newer version than the failed one is installed");
                r = AgentUpdate.Check(st, pub, "2.9.0", Path.Combine(dir, "s3"), null, null);
                T.Check(r.Path != null, "failed: nothing failed, as before");

                T.Check(AgentVersions.StateText(AgentVersions.NotStarted) != null && AgentVersions.StateText(AgentVersions.NotStarted).Contains("App Control"), "failed: the viewer explains it");
                T.Check(AgentVersions.Reason(AgentVersions.NotStarted).Contains("did not start"), "failed: the reason in one sentence");

                // The agent reads the file at its start and skips that version.
                string install = Path.Combine(dir, "agent");
                Directory.CreateDirectory(install);
                File.WriteAllText(Path.Combine(install, AgentUpdate.FailedFile), "2.9.1");
                Launcher launcher = new Launcher();
                AgentSelfUpdate u = new AgentSelfUpdate(st, pub, "2.9.0", install, launcher, null);
                T.Check(!u.Cycle(DateTime.UtcNow) && launcher.Started == 0, "failed: the agent does not start the helper for it");
                T.Eq(AgentVersions.NotStarted, u.State, "failed: the state the agent uploads says so");
            }
            finally
            {
                key.Dispose();
                Directory.Delete(dir, true);
            }
        }

        sealed class Launcher : IUpdateLauncher
        {
            public int Started;
            public void CopySelf(string to) { }
            public void StartDetached(string exe, string arguments) { Started++; }
        }

        static void LiveOwner()
        {
            MemoryLiveViewStore owner = new MemoryLiveViewStore();
            owner.Set(LiveViewWriter.RegOwner, "abc 2026-12-01T10:00:00Z");
            Agent.RemoveOwner(owner, "abc");
            T.Eq(null, owner.Get(LiveViewWriter.RegOwner), "removal: the device's live summary owner of this session is forgotten");
            owner.Set(LiveViewWriter.RegOwner, "abcd 2026-12-01T10:00:00Z");
            Agent.RemoveOwner(owner, "abc");
            T.Check(owner.Get(LiveViewWriter.RegOwner) != null, "removal: another session's is kept");
            Agent.RemoveOwner(owner, null);
            T.Check(owner.Get(LiveViewWriter.RegOwner) != null, "removal: without a session nothing is forgotten");
        }

        static int At(string s, string what)
        {
            return s.IndexOf(what, StringComparison.Ordinal);
        }

        static void Scripts()
        {
            string root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(typeof(AgentLifecycleTests).Assembly.Location), ".."));
            Dictionary<string, string> all = new Dictionary<string, string>();
            all["customer code"] = AgentScriptTemplate.Text;
            all["links"] = AgentScriptTemplate.Links;
            all["share"] = AgentScriptTemplate.Share;
            string[] files = { "Install-TrackViceAgent.ps1", "Install-TrackViceAgent-Links.ps1", "Install-TrackViceAgent-Share.ps1" };
            string[] texts = { AgentScriptTemplate.Text, AgentScriptTemplate.Links, AgentScriptTemplate.Share };
            for (int i = 0; i < files.Length; i++)
            {
                string f = Path.Combine(Path.Combine(root, "agent"), files[i]);
                if (File.Exists(f)) T.Check(File.ReadAllText(f).Replace("\r\n", "\n") == texts[i], "scripts: the copy in TrackVice is " + files[i]);
            }
            foreach (KeyValuePair<string, string> kv in all)
            {
                string s = kv.Value, n = "scripts (" + kv.Key + "): ";
                int clm = At(s, "$ExecutionContext.SessionState.LanguageMode -ne 'FullLanguage'");
                T.Check(clm > 0, n + "Constrained Language Mode is told apart");
                foreach (string net in new string[] { "[Net.", "New-Object", "[Convert]", "[IO.", "[Text." })
                {
                    int first = At(s, net);
                    T.Check(first < 0 || first > clm, n + "the check comes before " + net);
                }
                T.Check(At(s, "Control\\MiniNT") > 0 && At(s, "Control\\MiniNT") < At(s, "Get-ScheduledTask"), n + "Windows PE is told apart before the task is looked for");
                int other = At(s, "uploads to another place than this script");
                T.Check(other > 0 && other < At(s, "Nothing to do"), n + "another customer's agent is told before 'Nothing to do'");
                T.Check(s.Contains("Split([char[]]'?', 2)[0]") && s.Contains("-ne (Get-Place "), n + "a renewed SAS link of the same place is the same customer");
                int other2 = s.LastIndexOf("exit 0", other + 400, StringComparison.Ordinal);
                T.Check(other2 > other, n + "and the other agent is kept with exit 0");
                int start = At(s, "$process = Start-Process");
                T.Check(start > 0 && s.LastIndexOf("try {", start, StringComparison.Ordinal) > start - 20 && At(s, "App Control for Business is on, allow TrackVice.exe") > start, n + "a blocked TrackVice.exe gets a clear message");
                T.Check(!s.Contains("WDAC"), n + "the current name of the feature");
            }
            foreach (string s in new string[] { AgentScriptTemplate.Links, AgentScriptTemplate.Share })
            {
                int guard = At(s, "if (-not $useInstalled) {\n    $hash = (Get-FileHash");
                T.Check(guard > 0, "scripts: the installed exe, perhaps updated since, is not checked against $Sha256");
            }
            T.Check(!AgentScriptTemplate.Text.Contains("$Upload"), "scripts: the customer code script compares with the link in the code");
            T.Check(AgentScriptTemplate.Text.Contains("(Get-Place $code.u)"), "scripts: the customer code's upload link");
        }

        static void Uninstall()
        {
            string s = OffboardDevices.UninstallScript;
            T.Check(s.Contains("$env:ProgramW6432") && s.IndexOf("$env:ProgramW6432", StringComparison.Ordinal) < s.IndexOf("Join-Path", StringComparison.Ordinal), "uninstall: finds the agent also from 32-bit PowerShell");
            T.Check(s.Contains("Start-Process -FilePath $exe -ArgumentList '/agent-remove' -Wait -PassThru") && s.Contains("exit $process.ExitCode"), "uninstall: waits for TrackVice.exe and returns its exit code");
            T.Check(!s.Contains("& $exe"), "uninstall: not the call operator, which does not wait for a Windows program");
        }

        static void Overlap()
        {
            ScriptOverlap o = new ScriptOverlap();
            o.Customer = "Contoso"; o.Other = "Fabrikam"; o.Where = "the group Pilot";
            CheckLine c = ScriptOverlaps.Line(o);
            T.Check(c.Detail.Contains("whose script ran first") && !c.Detail.Contains("ran last"), "two customers: the first script's agent stays");
        }
    }
}
