namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.IO.Compression;
    using System.Security.AccessControl;
    using System.Text;

    // 3.1.2: where an update starts from as administrator, the permissions of the agent's task, the temporary folder of the
    // logs, links in a local upload folder, and uploads made to be slow to read.
    public static class V312SecBTests
    {
        public static void Run()
        {
            AccessLists();
            WorkFolder();
            HeldMsi();
            TaskAccess();
            UploadFolder();
            SlowUploads();
            Wired();
        }

        // Folders on Linux have no access list: this one remembers what was made through it.
        sealed class FakeAcl : IFolderAcl
        {
            public readonly HashSet<string> Made = new HashSet<string>(StringComparer.Ordinal);
            public Action<string> Before;
            public bool OtherOwner;
            public bool Trusted(string path) { return !OtherOwner; }
            public bool Restricted(string folder) { return Made.Contains(folder); }
            public void Create(string folder)
            {
                if (Before != null) Before(folder);
                bool there = Directory.Exists(folder);
                Directory.CreateDirectory(folder);
                if (!there) Made.Add(folder);
            }
        }

        static string Temp(string name)
        {
            string d = Path.Combine(Path.GetTempPath(), "trackvice-" + name + "-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(d);
            return d;
        }

        static void Link(string target, string link)
        {
            System.Diagnostics.Process.Start("ln", "-s " + target + " " + link).WaitForExit();
        }

        static bool Refused(Action a)
        {
            try { a(); return false; }
            catch (InvalidOperationException) { return true; }
        }

        static bool Only(string sddl)
        {
            DirectorySecurity s = new DirectorySecurity();
            s.SetSecurityDescriptorSddlForm(sddl);
            // Mono does not take this from the text.
            s.SetAccessRuleProtection(sddl.Contains("D:P"), false);
            return AdminFolderAcl.OnlyAdmins(s);
        }

        static void AccessLists()
        {
            RawSecurityDescriptor sd = new RawSecurityDescriptor(AdminFolderAcl.Sddl);
            T.Eq("S-1-5-32-544", sd.Owner.Value, "update folder: the administrators own it, not the person");
            T.Check((sd.ControlFlags & ControlFlags.DiscretionaryAclProtected) != 0, "update folder: nothing is inherited");
            foreach (GenericAce g in sd.DiscretionaryAcl)
            {
                CommonAce a = (CommonAce)g;
                bool admin = AgentGuard.TrustedOwner(a.SecurityIdentifier);
                T.Check(admin || (a.SecurityIdentifier.Value == "S-1-3-4" && a.AccessMask == 0x20000), "update folder: only SYSTEM and administrators have rights: " + a.SecurityIdentifier.Value);
                T.Check((a.AceFlags & (AceFlags.ObjectInherit | AceFlags.ContainerInherit)) == (AceFlags.ObjectInherit | AceFlags.ContainerInherit), "update folder: the same for what is in it");
            }
            T.Check(Only(AdminFolderAcl.Sddl) && AdminFolderAcl.OnlyAdmins(AdminFolderAcl.Only()) && AdminFolderAcl.Only().GetOwner(typeof(System.Security.Principal.SecurityIdentifier)).Value == "S-1-5-32-544", "update folder: its own access list is accepted when it is read back");
            T.Check(!Only("D:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;FA;;;S-1-5-21-1-2-3-1001)"), "update folder: one the person can write to is not");
            T.Check(!Only("D:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;CI;0x100026;;;BU)"), "update folder: one users can add to is not");
            T.Check(!Only("D:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;FA;;;S-1-3-4)"), "update folder: one that gives its owner all rights is not");
            T.Check(!Only("D:(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)"), "update folder: one that inherits is not");
        }

        static void WithElevated(string root, FakeAcl acl, Action a)
        {
            Func<bool> e = UpdateFolder.Elevated;
            IFolderAcl was = UpdateFolder.Acl;
            Func<string> r = UpdateFolder.AdminRoot;
            try
            {
                UpdateFolder.Elevated = delegate { return true; };
                UpdateFolder.Acl = acl;
                UpdateFolder.AdminRoot = delegate { return root; };
                a();
            }
            finally
            {
                UpdateFolder.Elevated = e;
                UpdateFolder.Acl = was;
                UpdateFolder.AdminRoot = r;
            }
        }

        static void WorkFolder()
        {
            string root = Temp("secb");
            try
            {
                FakeAcl acl = new FakeAcl();
                WithElevated(root, acl, delegate
                {
                    string a = UpdateFolder.New("3.2.0"), b = UpdateFolder.New("3.2.0");
                    T.Check(Path.GetDirectoryName(a) == root && acl.Made.Contains(a) && acl.Made.Contains(b), "update folder: as administrator it is made with its access list in the administrator's place");
                    T.Check(a != b && Path.GetFileName(a).Length == "TrackVice-update-3.2.0-".Length + 32, "update folder: a new one each time, with a name that cannot be guessed");
                    T.Eq("3.2.0", AppUpdate.FolderVersion(Path.Combine(a, "TrackVice.msi")), "update folder: the helper still reads the version from it");
                    T.Check(Path.GetDirectoryName(UpdateFolder.New("..\\..\\x/../y")) == root, "update folder: a version with a path in it stays in the folder");
                    T.Check(Path.GetDirectoryName(ToolGet.LogVice.NewTempFolder()) == root && Path.GetDirectoryName(ToolGet.PolicyVice.NewWorkFolder()) == root, "tool download: as administrator LogVice and PolicyVice use such a folder too");

                    UpdateFolder.Require(a);
                    string own = Path.Combine(root, "TrackVice-update-9.9.9");
                    Directory.CreateDirectory(own);
                    T.Check(Refused(delegate { UpdateFolder.Require(own); }), "update folder: as administrator the helper does not start from a folder someone else made");
                    acl.OtherOwner = true;
                    T.Check(Refused(delegate { UpdateFolder.Require(a); }), "update folder: nor from one that someone else owns");
                    acl.OtherOwner = false;

                    // Someone makes the folder in the moment before TrackVice does.
                    acl.Before = delegate (string d) { Directory.CreateDirectory(d); };
                    T.Check(Refused(delegate { UpdateFolder.New("3.2.0"); }), "update folder: a folder that is there already is not used");
                    acl.Before = null;

                    // Old ones are removed, except those in use, just made, or not TrackVice's.
                    DateTime later = DateTime.UtcNow.AddHours(1);
                    UpdateFolder.CleanUpAdmin(b, DateTime.UtcNow);
                    T.Check(Directory.Exists(a), "update folder: one just made is kept");
                    UpdateFolder.CleanUpAdmin(b, later);
                    T.Check(!Directory.Exists(a) && Directory.Exists(b), "update folder: an old one is removed, but not the one TrackVice runs from");
                    T.Check(Directory.Exists(own), "update folder: a folder of someone else is not touched");

                    if (Path.DirectorySeparatorChar == '/')
                    {
                        string link = Path.Combine(root, "TrackVice-update-link");
                        Link(b, link);
                        acl.Made.Add(link);
                        T.Check(!UpdateFolder.Safe(link), "update folder: a link is not safe");
                        UpdateFolder.CleanUpAdmin(null, later);
                        T.Check(AgentFolder.IsLink(link), "update folder: a link is not followed or removed");
                        UpdateFolder.AdminRoot = delegate { return link; };
                        T.Check(Refused(delegate { UpdateFolder.New("3.2.0"); }), "update folder: not made under a link");
                    }
                    UpdateFolder.AdminRoot = delegate { return Path.Combine(root, "none"); };
                    T.Check(Refused(delegate { UpdateFolder.New("3.2.0"); }), "update folder: without the administrator's place nothing is downloaded");
                });
                T.Check(!UpdateFolder.Elevated(), "update folder: not elevated in the tests");
                string dir = Path.Combine(root, "TrackVice-update-9.9.9");
                UpdateFolder.Require(dir);
                T.Check(Path.GetDirectoryName(ToolGet.LogVice.NewWorkFolder()) == AppUpdate.UpdatesRoot, "tool download: without administrator rights the folder is the person's, as before");
            }
            finally { try { Directory.Delete(root, true); } catch (Exception) { } }
        }

        // The wait for another installation, with the MSI held open, works the same from the administrator's folder.
        static void HeldMsi()
        {
            string root = Temp("secb-msi");
            try
            {
                WithElevated(root, new FakeAcl(), delegate
                {
                    string file = Path.Combine(UpdateFolder.New("3.2.0"), "TrackVice.msi");
                    File.WriteAllBytes(file, new byte[] { 1, 2, 3 });
                    UpdateJob job = new UpdateJob(new string[] { "--apply-update", "msi:" + AppUpdate.FileHash(file), file, Path.Combine(root, "TrackVice.exe"), "2147483000" });
                    T.Eq("3.2.0", job.Version, "held MSI: the version is known");
                    int asked = 0, ran = 0;
                    DateTime now = new DateTime(2026, 12, 21, 12, 0, 0, DateTimeKind.Utc);
                    job.Now = delegate { return now; };
                    job.Sleep = delegate (int ms) { now = now.AddMilliseconds(ms); };
                    job.Busy = delegate { return ++asked < 4; };
                    bool open = false;
                    Func<IDisposable> hold = job.Hold;
                    job.Hold = delegate { open = true; return hold(); };
                    job.RunMsi = delegate { ran++; return ran == 1 ? 1618 : 0; };
                    job.StartAgain = delegate { return null; };
                    Progress p = new Progress();
                    job.Run(p);
                    T.Check(job.Result == 0 && ran == 2 && open && p.Problems.Count == 0, "held MSI: it waits, tries again after 1618 and installs");
                    T.Check(p.Lines.Contains(InstallerWait.WaitText), "held MSI: the wait is shown");
                });
            }
            finally { try { Directory.Delete(root, true); } catch (Exception) { } }
        }

        sealed class Progress : IUpdateProgress
        {
            public readonly List<string> Lines = new List<string>(), Problems = new List<string>();
            public void Status(string text) { Lines.Add(text); }
            public void Problem(string text) { Problems.Add(text); }
            public void Finish() { }
            public void AllowStop(bool on) { }
            public bool StopRequested { get { return false; } }
        }

        sealed class FakeTask : ITaskAccess
        {
            public string Sddl;
            public int Writes;
            public bool Fail;
            public string Read() { if (Fail) throw new UnauthorizedAccessException("no"); return Sddl; }
            public void Write(string sddl) { Writes++; Sddl = sddl; }
        }

        static void TaskAccess()
        {
            foreach (GenericAce g in new RawSecurityDescriptor(AgentFiles.TaskSddl).DiscretionaryAcl)
            {
                CommonAce a = (CommonAce)g;
                if (!AgentGuard.TrustedOwner(a.SecurityIdentifier)) T.Check(a.SecurityIdentifier.Value == "S-1-5-11" && a.AccessMask == 0x120089, "task: signed-in users may only read it");
            }
            List<string> log = new List<string>();
            FakeTask t = new FakeTask();
            t.Sddl = "D:P(A;;FA;;;SY)(A;;FA;;;BA)(A;;FRFX;;;AU)";
            T.Check(AgentTaskAccess.Narrow(t, log.Add) && t.Writes == 1 && t.Sddl == AgentFiles.TaskSddl && log.Count == 1, "task: the access list of an older agent is narrowed once");
            T.Check(!AgentTaskAccess.Narrow(t, log.Add) && t.Writes == 1 && log.Count == 1, "task: the next start changes nothing");
            t.Sddl = "O:BAG:BAD:P(A;;FA;;;SY)(A;;FA;;;BA)(A;;0x1200a9;;;AU)(A;;FA;;;SY)";
            T.Check(AgentTaskAccess.IsOld(t.Sddl), "task: the same list as Windows writes it is known too");
            foreach (string other in new string[] { null, "", "nonsense", "D:P(A;;FA;;;SY)(A;;FA;;;BA)", "D:P(A;;FA;;;BA)(A;;FRFX;;;BU)", "D:P(A;;FA;;;BA)(A;;FA;;;AU)", "D:P(D;;FX;;;AU)(A;;FA;;;BA)(A;;FRFX;;;AU)" })
            {
                t.Sddl = other;
                T.Check(!AgentTaskAccess.Narrow(t, log.Add) && t.Writes == 1, "task: a list TrackVice did not make is left alone: " + (other ?? "none"));
            }
            t.Fail = true;
            T.Check(!AgentTaskAccess.Narrow(t, log.Add) && log.Count == 2, "task: when it cannot be read the agent says so and goes on");
        }

        static void UploadFolder()
        {
            string root = Temp("secb-up"), other = Temp("secb-other");
            try
            {
                FolderStore st = new FolderStore(root);
                st.Put("sessions/a.json.gz", new byte[] { 1 }, null);
                st.Put("sessions/a.json.gz", new byte[] { 2, 3 }, null);
                T.Eq(2, st.Get("sessions/a.json.gz").Length, "upload folder: a file is replaced as before");
                if (Path.DirectorySeparatorChar != '/') return;
                Link(other, Path.Combine(root, "agent"));
                bool refused = false;
                try { st.Put("agent/requests/x.json", new byte[] { 1 }, null); }
                catch (StoreException) { refused = true; }
                T.Check(refused && Directory.GetFileSystemEntries(other).Length == 0, "upload folder: no folder is made on the other side of a link");

                // A file put at the name between the check and the write is not written to.
                string tmp = Path.Combine(root, "b.tmp");
                File.WriteAllText(tmp, "x");
                bool there = false;
                try { FolderStore.WriteBytes(tmp, new byte[] { 1 }); }
                catch (IOException) { there = true; }
                T.Check(there && File.ReadAllText(tmp) == "x", "upload folder: a file that is there is not written into");
            }
            finally
            {
                try { File.Delete(Path.Combine(root, "agent")); } catch (Exception) { }
                try { Directory.Delete(root, true); } catch (Exception) { }
                try { Directory.Delete(other, true); } catch (Exception) { }
            }
        }

        static byte[] Repeat(string head, string unit, string tail, int bytes)
        {
            using (MemoryStream m = new MemoryStream())
            {
                using (GZipStream g = new GZipStream(m, CompressionLevel.Optimal, true))
                {
                    StringBuilder b = new StringBuilder(head);
                    for (int n = bytes / unit.Length; n > 1; n--) b.Append(unit);
                    byte[] d = Encoding.ASCII.GetBytes(b.Append(unit.TrimEnd(',')).Append(tail).ToString());
                    g.Write(d, 0, d.Length);
                }
                return m.ToArray();
            }
        }

        static string Why(byte[] d)
        {
            try { AgentData.Unpack(d); return null; }
            catch (StoreException ex) { return ex.Message; }
        }

        static void SlowUploads()
        {
            // The work is counted in objects, not in time, so the test says the same on a slow machine.
            string why = Why(Repeat("{\"Events\":[", "{},", "]}", 4 << 20));
            T.Check(why != null && why.Contains(Session.ObjectLimit(4 << 20).ToString().Substring(0, 3)), "slow upload: a few MB of empty entries stop at the limit for their size: " + why);
            why = Why(Repeat("{\"Events\":[", "{},", "]}", 32 << 20));
            T.Check(why != null && why.Contains("unpacks to far more"), "slow upload: one that unpacks to hundreds of times its size is refused before it is read");
            T.Check(Session.ObjectLimit(4 << 20) < Session.MaxObjects / 10 && Session.ObjectLimit(long.MaxValue / 2) == Session.MaxObjects && Session.ObjectLimit(0) == 200000, "slow upload: the limit follows the size, up to the one before");

            // The most entries for its size that TrackVice itself can write, far beyond a real session.
            Session s = new Session();
            for (int i = 0; i < 90000; i++) s.Names.Add(new Pair("k" + i, "v"));
            for (int i = 0; i < 30000; i++) { TEvent e = new TEvent(); e.Text = "t"; e.TimeUtc = new DateTime(2026, 12, 21, 0, 0, 0, DateTimeKind.Utc).AddSeconds(i); s.Events.Add(e); }
            Session r = AgentData.Unpack(AgentData.Pack(s));
            T.Check(r.Names.Count == 90000 && r.Events.Count == 30000, "slow upload: a very large session is read whole");
        }

        static void Wired()
        {
            string update = File.ReadAllText(Path.Combine("src", "AppUpdate.cs"));
            T.Check(update.Contains("string dir = UpdateFolder.New(r.Latest);") && update.IndexOf("UpdateFolder.Require(dir);") < update.IndexOf("File.Copy(Program.Location, helper, true);") && update.Contains("UpdateFolder.Require(dir);"), "update folder: the download and the helper use it");
            T.Check(File.ReadAllText(Path.Combine("src", "Report.cs")).Contains("ToolGet.CreatePrivateFolder(tmp);"), "logs: the temporary folder of the zip is private");
            T.Check(File.ReadAllText(Path.Combine("src", "Agent.cs")).Contains("AgentTaskAccess.Narrow(new WinTaskAccess(), Log);"), "task: the installed agent narrows it at its start");
            foreach (string f in new string[] { "Report.cs", "Agent.cs", "AppUpdate.cs" })
                T.Check(!File.ReadAllText(Path.Combine("src", f)).Contains("FRFX"), "task: no other access list in " + f);
        }
    }
}
