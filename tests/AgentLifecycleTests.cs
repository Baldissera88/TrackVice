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
            LegacyPlace();
            LegacyMove();
            UpdateThenRemoved();
            RemovedMark();
            ScriptChecks();
            WatchWaits();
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

        sealed class GoneOps : IUpdateOps, IUpdateWatch, IUpdateRemoval
        {
            public readonly List<string> Did = new List<string>();
            public bool Starts, Gone;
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
            // The new version starts and removes the agent before the helper looks: its start mark is gone with the folder.
            public bool WaitForStart(int ms) { Did.Add("watch"); return Starts; }
            public void Started(string target) { Did.Add("started"); }
            public void MarkFailed() { Did.Add("failed"); }
            public bool Removed() { return Gone; }
        }

        static void UpdateThenRemoved()
        {
            List<string> log = new List<string>();
            Action<string> l = delegate (string s) { log.Add(s); };

            GoneOps gone = new GoneOps();
            gone.Gone = true;
            T.Eq(0, UpdateApply.Run(gone, "new.exe", "agent.exe", "AB", l), "update and removal: the helper ends without an error");
            T.Eq("wait,replace,delete new.exe,clear,start,watch", string.Join(",", gone.Did.ToArray()), "update and removal: nothing is put back, marked as failed or started again");
            T.Check(!log.Exists(delegate (string s) { return s.Contains("did not start") || s.Contains("started again"); }), "update and removal: nothing is logged after the task was started, so no agent.log is left in the folder");

            GoneOps quick = new GoneOps();
            quick.Gone = true;
            quick.Starts = true;
            log.Clear();
            T.Eq(0, UpdateApply.Run(quick, "new.exe", "agent.exe", "AB", l), "update and removal: a start seen just before the removal");
            T.Check(!quick.Did.Contains("started") && !log.Exists(delegate (string s) { return s.Contains("replaced and the agent is started again"); }), "update and removal: then too nothing more is written to the folder");

            GoneOps there = new GoneOps();
            T.Eq(1, UpdateApply.Run(there, "new.exe", "agent.exe", "AB", l), "update and removal: an agent that is still there and did not start");
            T.Eq("wait,replace,delete new.exe,clear,start,watch,stop,restore,failed,start", string.Join(",", there.Did.ToArray()), "update and removal: is put back as before");

            T.Check(new WinUpdateOps(delegate (string a) { return 0; }, "x", delegate { return true; }).Removed(), "update and removal: the Windows helper asks whether the key is gone");
            T.Check(!new WinUpdateOps(delegate (string a) { return 0; }, "x", delegate { throw new InvalidOperationException(); }).Removed(), "update and removal: a key that cannot be read counts as there, so rollback still works");
            T.Check(!new WinUpdateOps(delegate (string a) { return 0; }, "x").Removed(), "update and removal: without the check, as before");

            // The folder after such a removal: only the running helper is left, renamed, and the folder, both at the restart.
            string dir = Path.Combine("pf", "TrackVice Agent");
            FakeFiles f = Installed(dir);
            string helper = Path.Combine(dir, AgentUpdate.HelperName);
            f.All.Add(helper);
            f.InUse.Add(helper);
            AgentFiles.Remove(f, dir);
            T.Check(f.All.Count == 1 && f.All[0].Contains(AgentUpdate.HelperName + AgentFiles.DeleteMark) && f.AtRestart.Count == 2 && f.AtRestart[1] == dir, "update and removal: the helper that still runs goes at the restart, with the folder");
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

        // ---- agents of 2.8 and older that ran as a 32-bit process (ARM64) ----

        static void LegacyPlace()
        {
            T.Eq(@"C:\Program Files (x86)", AgentFiles.LegacyFolderFor(@"C:\Program Files (x86)", "", @"C:\Program Files"), "legacy: Program Files (x86) from its variable");
            T.Eq(@"C:\Program Files (x86)", AgentFiles.LegacyFolderFor(null, @"C:\Program Files (x86)", @"C:\Program Files"), "legacy: or from the special folder");
            T.Eq(null, AgentFiles.LegacyFolderFor(@"C:\Program Files\", "", @"C:\Program Files"), "legacy: the same folder is not a second place");
            T.Eq(null, AgentFiles.LegacyFolderFor(" ", null, @"C:\Program Files"), "legacy: none on a 32-bit Windows");

            T.Check(AgentFiles.LegacyFor(true, false, true), "legacy: only the key under WOW6432Node has the upload link");
            T.Check(!AgentFiles.LegacyFor(true, true, true), "legacy: a key in the 64-bit view wins");
            T.Check(!AgentFiles.LegacyFor(true, false, false), "legacy: no agent at all");
            T.Check(!AgentFiles.LegacyFor(false, false, true), "legacy: a 32-bit Windows has one view");

            T.Eq(Path.Combine(@"C:\Program Files (x86)", "TrackVice Agent"), Agent.InstallDirFor(true, @"C:\Program Files", @"C:\Program Files (x86)"), "legacy: the agent, its update helper and rollback use the folder it runs from");
            T.Eq(Path.Combine(@"C:\Program Files", "TrackVice Agent"), Agent.InstallDirFor(false, @"C:\Program Files", @"C:\Program Files (x86)"), "legacy: a moved agent uses Program Files");
            T.Eq(Path.Combine(@"C:\Program Files", "TrackVice Agent"), Agent.InstallDirFor(true, @"C:\Program Files", null), "legacy: without Program Files (x86) the usual folder");

            List<string> dirs = AgentFiles.InstallDirs(@"C:\Program Files", @"C:\Program Files (x86)");
            T.Check(dirs.Count == 2 && dirs[0] == Path.Combine(@"C:\Program Files", "TrackVice Agent") && dirs[1] == Path.Combine(@"C:\Program Files (x86)", "TrackVice Agent"), "legacy: removal deletes both folders, the 64-bit one first");
            T.Eq(1, AgentFiles.InstallDirs(@"C:\Program Files", null).Count, "legacy: one folder where there is no Program Files (x86)");
            T.Eq(1, AgentFiles.InstallDirs(@"C:\Program Files", @"c:\program files").Count, "legacy: the same folder once");

            // Removal: both registry views and both folders.
            string src = File.ReadAllText(Path.Combine("src", "Agent.cs"));
            int at = src.IndexOf("public static int Remove(bool stopOthers)", StringComparison.Ordinal);
            int end = src.IndexOf("public static void RemoveOwner", at, StringComparison.Ordinal);
            string remove = src.Substring(at, end - at);
            T.Check(remove.Contains("AgentFiles.Views()") && remove.Contains("AgentFiles.InstallDirs(") && remove.Contains("foreach (string d in dirs) AgentFiles.Remove("), "legacy: removal deletes the key under WOW6432Node and the folder in Program Files (x86) too");
            T.Check(AgentFiles.Known.Length > 0 && AgentFiles.IsOurs(AgentUpdate.HelperName), "legacy: the old folder's helper is the agent's own file");

            string u = OffboardDevices.UninstallScript;
            int w = u.IndexOf("$env:ProgramW6432", StringComparison.Ordinal), x = u.IndexOf("${env:ProgramFiles(x86)}", StringComparison.Ordinal);
            T.Check(w >= 0 && x > w && x < u.IndexOf("Start-Process", StringComparison.Ordinal), "legacy: the uninstall script finds an agent in Program Files (x86) when there is none in Program Files");
        }

        sealed class MoveOps : IAgentMoveOps
        {
            public readonly List<string> Did = new List<string>();
            public bool Helper;
            public string KeysFail, FilesFail, TaskFail;

            public bool HelperRuns(string dir) { Did.Add("helper " + dir); return Helper; }
            public string CopyKeys() { Did.Add("keys"); return KeysFail; }
            public void DeleteNewKeys() { Did.Add("undo keys"); }
            public void DeleteOldKeys() { Did.Add("old keys"); }
            public string CopyFiles(string fromDir, string toDir) { Did.Add("files " + fromDir + " > " + toDir); return FilesFail; }
            public string CreateTask(string exe) { Did.Add("task " + exe); return TaskFail; }
            public void RemoveDir(string dir) { Did.Add("remove " + dir); }
        }

        static void LegacyMove()
        {
            string oldDir = Path.Combine("x86", "TrackVice Agent"), newDir = Path.Combine("pf", "TrackVice Agent");
            List<string> log = new List<string>();
            Action<string> l = delegate (string t) { log.Add(t); };

            MoveOps none = new MoveOps();
            T.Check(AgentMove.Run(none, false, oldDir, newDir, l) == AgentMove.Result.NotNeeded && none.Did.Count == 0, "move: an agent in the 64-bit place is left as it is");
            T.Check(AgentMove.Run(none, true, null, newDir, l) == AgentMove.Result.NotNeeded && AgentMove.Run(none, true, newDir, newDir, l) == AgentMove.Result.NotNeeded && none.Did.Count == 0, "move: nothing to move without a second folder");

            MoveOps ok = new MoveOps();
            T.Check(AgentMove.Run(ok, true, oldDir, newDir, l) == AgentMove.Result.Moved, "move: an old agent is moved");
            T.Eq("helper " + oldDir + ",keys,files " + oldDir + " > " + newDir + ",task " + Path.Combine(newDir, "TrackVice.exe") + ",old keys,remove " + oldDir, string.Join(",", ok.Did.ToArray()),
                "move: key (with the upload link) first, then the files and the task, and only then the old key and folder are deleted");
            T.Check(log[log.Count - 1].Contains("upload link, session and settings are kept"), "move: the log says nothing was lost");

            MoveOps helper = new MoveOps();
            helper.Helper = true;
            T.Check(AgentMove.Run(helper, true, oldDir, newDir, l) == AgentMove.Result.Kept && helper.Did.Count == 1, "move: an update helper that still waits in the old folder is not pulled away from it");
            T.Check(log[log.Count - 1].Contains("next start"), "move: it is moved at the next start");

            foreach (string step in new string[] { "keys", "files", "task" })
            {
                MoveOps bad = new MoveOps();
                if (step == "keys") bad.KeysFail = "access denied";
                if (step == "files") bad.FilesFail = "disk full";
                if (step == "task") bad.TaskFail = "schtasks returned 1";
                T.Check(AgentMove.Run(bad, true, oldDir, newDir, l) == AgentMove.Result.Kept, "move: a failed " + step + " step keeps the agent where it is");
                T.Check(bad.Did.Contains("undo keys") && bad.Did.Contains("remove " + newDir), "move: after a failed " + step + " step the new key and folder are taken back");
                T.Check(!bad.Did.Contains("old keys") && !bad.Did.Contains("remove " + oldDir), "move: after a failed " + step + " step the old key and folder are kept");
                T.Check(log[log.Count - 1].Contains("stays in " + oldDir) && log[log.Count - 1].Contains("next start tries again"), "move: the log says why and that it works there");
            }

            List<string> carried = new List<string>(AgentMove.Carried);
            T.Check(carried.Contains(AgentUpdate.SeenFile) && carried.Contains(AgentUpdate.FailedFile), "move: the versions seen and the one that failed go along, so no older version is installed after the move");
            T.Check(carried.Contains(AgentAlerts.FileName) && carried.Contains("agent.log"), "move: the alerts sent and the log go along");
            T.Check(!carried.Contains(AgentUpdate.HelperName) && !carried.Contains(AgentUpdate.StartedFile) && !carried.Contains("TrackVice.exe.old"), "move: the update's helper and backup stay behind");
            foreach (string n in AgentMove.Carried) T.Check(AgentFiles.IsOurs(n), "move: " + n + " is a file the agent makes");

            // The old folder after the move: everything goes, the exe that runs at the next restart.
            FakeFiles old = Installed(oldDir);
            old.InUse.Add(Path.Combine(oldDir, "TrackVice.exe"));
            AgentFiles.Remove(old, oldDir);
            T.Check(old.All.Count == 1 && old.AtRestart.Contains(oldDir), "move: the old folder is deleted, the running exe and the folder at the restart");
        }

        static void RemovedMark()
        {
            T.Check(AgentRemoval.ShouldAsk(true, "2.9.0") && AgentRemoval.ShouldAsk(true, "3.0.1"), "removed: a running agent of 2.9 or newer is asked to end itself");
            T.Check(!AgentRemoval.ShouldAsk(true, "2.8.1") && !AgentRemoval.ShouldAsk(true, "2.2.0"), "removed: an older agent does not know the request and is stopped at once, as before");
            T.Check(!AgentRemoval.ShouldAsk(false, "2.9.0") && !AgentRemoval.ShouldAsk(true, null) && !AgentRemoval.ShouldAsk(true, "x"), "removed: no running agent, or no version, nothing to wait for");
            T.Check(AgentFiles.IsOurs(AgentRemoval.AskFile), "removed: the request is deleted with the agent's files");
            T.Check(AgentRemoval.WaitMs >= 30000 && AgentRemoval.WaitMs <= 120000, "removed: /agent-remove waits long enough for the last upload, not for ever");

            DateTime now = new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc);
            Session s = new Session();
            s.Computer = "CONTOSO-LT0417";
            T.Check(!AgentData.Summary(s, now, false).ContainsKey(AgentRemoval.Meta), "removed: an agent that runs says nothing about it");
            AgentRemoval.Mark(s, now);
            AgentRemoval.Mark(s, now.AddMinutes(5));
            Dictionary<string, string> m = AgentData.Summary(s, now, false);
            T.Eq("2026-12-13T10:00:00.0000000Z", m.ContainsKey(AgentRemoval.Meta) ? m[AgentRemoval.Meta] : null, "removed: the last upload has the time of the removal, the first one kept");

            StoreEntry silent = Entry(now.AddHours(-3), null);
            RemoteDeployment before = AgentData.ToDeployment(silent, now);
            T.Check(before.StateText.StartsWith("No upload for"), "removed: without the mark, as before: no upload (" + before.StateText + ")");
            StoreEntry gone = Entry(now.AddHours(-3), "2026-12-13T07:00:00.0000000Z");
            RemoteDeployment d = AgentData.ToDeployment(gone, now);
            T.Check(d.StateText.StartsWith(AgentData.RemovedText + " · ") && !d.StateText.Contains("No upload"), "removed: the list says the agent was removed (" + d.StateText + ")");
            T.Check(d.State == State.Pending && d.EndUtc.HasValue, "removed: not installing and not unknown, and it has ended");

            // The running agent takes the request from its folder, and /agent-remove asks before it stops the task.
            string src = File.ReadAllText(Path.Combine("src", "Agent.cs"));
            int at = src.IndexOf("public static int Remove(bool stopOthers)", StringComparison.Ordinal);
            T.Check(at > 0 && src.IndexOf("AskToRemove(", at, StringComparison.Ordinal) < src.IndexOf("/End /TN", at, StringComparison.Ordinal), "removed: /agent-remove asks the agent before it ends the task");
            T.Check(src.Contains("bool last = o.Once || (decision.Remove && !hold) || asked;") && src.Contains("if (asked) AgentRemoval.Mark(e.S, now);"), "removed: the request makes the next upload the last one, marked");
        }

        static StoreEntry Entry(DateTime last, string removed)
        {
            StoreEntry e = new StoreEntry();
            e.Name = "sessions/contoso-lt0417.json.gz";
            e.ModifiedUtc = last;
            e.Meta["computer"] = "CONTOSO-LT0417";
            e.Meta["items"] = "10";
            e.Meta["done"] = "4";
            e.Meta["failed"] = "0";
            e.Meta["active"] = "1";
            e.Meta["idle"] = "0";
            e.Meta["updated"] = last.ToString("o", System.Globalization.CultureInfo.InvariantCulture);
            if (removed != null) e.Meta[AgentRemoval.Meta] = removed;
            return e;
        }

        static void ScriptChecks()
        {
            string[] names = { "customer", "links", "share" };
            string[] scripts = { AgentScriptTemplate.Text, AgentScriptTemplate.Links, AgentScriptTemplate.Share };
            for (int i = 0; i < scripts.Length; i++)
            {
                string s = scripts[i].Replace("\r\n", "\n");
                string n = "scripts " + names[i] + ": ";
                T.Check(!s.Contains("Get-ItemProperty -Path 'HKLM:\\SOFTWARE\\TrackVice\\Agent'"), n + "the agent's key is not read through HKLM:, which 32-bit PowerShell maps to WOW6432Node");
                int fn = s.IndexOf("function Get-AgentValue", StringComparison.Ordinal);
                T.Check(fn > 0 && s.IndexOf("foreach ($view in 'Registry64', 'Registry32')", fn, StringComparison.Ordinal) > fn && s.Contains("[Microsoft.Win32.RegistryView]::$view"), n + "the 64-bit view first, then WOW6432Node of an old 32-bit agent");
                T.Check(s.Contains("$installedUpload = Get-AgentValue -Name 'Upload'") && s.Contains("$registered = Get-AgentValue -Name 'Version'"), n + "the one-agent check also runs in 32-bit PowerShell");
                T.Check(!s.Contains("so it also runs in Constrained Language Mode"), n + "no comment that says the retry runs in Constrained Language Mode, where the script stops at the top");
                T.Check(s.Contains("$ExecutionContext.SessionState.LanguageMode -ne 'FullLanguage'"), n + "the script still stops in Constrained Language Mode");
                int nf = s.IndexOf("if ($status -eq 404) {", StringComparison.Ordinal), refused = s.IndexOf("if ($status -eq 401 -or $status -eq 403) {", StringComparison.Ordinal);
                T.Check(nf > 0 && refused > nf && s.IndexOf("$Name is not on $HostName (HTTP 404)", nf, StringComparison.Ordinal) < refused, n + "a 404 says the file is not there and names it");
                T.Check(s.IndexOf("lacks Read", nf, StringComparison.Ordinal) > refused, n + "only a refused link says it expired or lacks Read");
                T.Check(s.Contains("[string]$Name = 'TrackVice.exe'") && s.Contains("$Name could not be downloaded from $HostName after 5 attempts"), n + "the messages name what was downloaded");
                int exe = s.IndexOf("$agentExe = Join-Path (Join-Path $programFiles", StringComparison.Ordinal), x86 = s.IndexOf("${env:ProgramFiles(x86)}", StringComparison.Ordinal);
                T.Check(exe > 0 && x86 > exe && x86 < s.IndexOf("Get-ScheduledTask", StringComparison.Ordinal), n + "an agent of 2.8 or older in Program Files (x86) counts as installed");
            }
            T.Check(AgentScriptTemplate.Text.Contains("-Name 'agent/latest.json' -Action") && AgentScriptTemplate.Text.Contains("-Name $blob -Action"), "scripts customer: a missing agent/latest.json or exe is named");
        }

        // The helper's start check against a real folder: it waits while the new version starts and sees its mark.
        static void WatchWaits()
        {
            string dir = TempDir();
            try
            {
                WinUpdateOps ops = new WinUpdateOps(delegate (string a) { return 0; }, dir);
                string mark = Path.Combine(dir, AgentUpdate.StartedFile);

                // A mark left by the version that ran before is cleared, so it does not count as a start.
                AgentUpdate.MarkStarted(dir, "2.9.0");
                ops.ClearStarted();
                DateTime t0 = DateTime.UtcNow;
                T.Check(!ops.WaitForStart(1500), "start check: no new mark within the time, no start");
                T.Check((DateTime.UtcNow - t0).TotalMilliseconds >= 1000, "start check: it waited before it gave up");

                // The new version writes its mark while the helper waits.
                System.Threading.Thread late = new System.Threading.Thread(delegate ()
                {
                    System.Threading.Thread.Sleep(1200);
                    AgentUpdate.MarkStarted(dir, "2.9.1");
                });
                late.Start();
                t0 = DateTime.UtcNow;
                bool seen = ops.WaitForStart(20000);
                late.Join();
                T.Check(seen, "start check: a mark written while it waits is seen");
                T.Check((DateTime.UtcNow - t0).TotalSeconds < 15, "start check: it stops waiting once the mark is there");
                T.Eq("2.9.1", File.ReadAllText(mark), "start check: the mark is the new version's");

                // The whole helper with the start check: the new version did not start, so the backup is put back.
                string target = Path.Combine(dir, "TrackVice.exe");
                File.WriteAllText(target, "new");
                File.WriteAllText(target + ".old", "old");
                File.WriteAllText(Path.Combine(dir, AgentUpdate.TriedFile), "2.9.1");
                ops.ClearStarted();
                if (!ops.WaitForStart(0))
                {
                    ops.Restore(target);
                    ops.MarkFailed();
                }
                T.Eq("old", File.ReadAllText(target), "start check: without a start the earlier exe is put back");
                T.Eq("2.9.1", AgentUpdate.ReadFailed(dir), "start check: and the version is kept as failed");
            }
            finally { Directory.Delete(dir, true); }
        }
    }
}
