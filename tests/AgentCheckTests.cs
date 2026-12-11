namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Security.Cryptography;

    // TrackVice.exe /agent-check: each line from what was read on the device, and the exit code.
    public static class AgentCheckTests
    {
        static readonly DateTime Now = new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);
        const string Dir = @"C:\Program Files\TrackVice Agent";
        const string Hash = "0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF";

        static string Task(string user, string command, string args, bool boot, bool enabled)
        {
            return "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">"
                + (boot ? "<Triggers><BootTrigger><Enabled>true</Enabled></BootTrigger></Triggers>" : "<Triggers><LogonTrigger/></Triggers>")
                + "<Principals><Principal id=\"Author\"><UserId>" + user + "</UserId><RunLevel>HighestAvailable</RunLevel></Principal></Principals>"
                + "<Settings><Enabled>" + (enabled ? "true" : "false") + "</Enabled></Settings>"
                + "<Actions Context=\"Author\"><Exec><Command>" + command + "</Command><Arguments>" + args + "</Arguments></Exec></Actions></Task>";
        }

        static AgentFacts Good(RSACryptoServiceProvider key)
        {
            AgentFacts f = new AgentFacts();
            f.Admin = true;
            f.KeyThere = true;
            f.InstallDir = Dir;
            f.DirThere = f.ExeThere = true;
            f.DirAces = new List<AceFact>();
            f.DirAces.Add(AceFact.Make(AclFacts.SystemSid, "SYSTEM", true, true, true));
            f.DirAces.Add(AceFact.Make(AclFacts.AdminsSid, "Administrators", true, true, true));
            f.DirAces.Add(AceFact.Make("S-1-5-32-545", "Users", true, true, false));
            f.ExeAces = new List<AceFact>(f.DirAces);
            f.KeyAces = new List<AceFact>();
            f.KeyAces.Add(AceFact.Make(AclFacts.SystemSid, "SYSTEM", true, true, true));
            f.KeyAces.Add(AceFact.Make(AclFacts.AdminsSid, "Administrators", true, true, true));
            f.TaskXml = Agent.TaskXml(Path.Combine(Dir, "TrackVice.exe").Replace('/', '\\'));
            f.ExeVersion = "2.2.1";
            f.ExeSha256 = Hash;
            f.Upload = "https://contoso.blob.core.windows.net/tv-contoso?sv=2024-11-04&si=upload&sr=c&sig=SECRETSIG";
            f.UpdateLink = "https://contoso.blob.core.windows.net/trackvice-agent?sv=2024-11-04&se=2031-11-01T00%3A00%3A00Z&sr=c&sp=r&sig=SECRETSIG";
            f.UpdateKey = UpdateKeys.PublicKey(key);
            f.Manifest = Manifest("2.2.1", Hash, key);
            f.LogTail = new List<string>(new string[]
            {
                "2026-12-02 09:00:00 Agent 2.2.1 started, session abc, uploading to contoso",
                "2026-12-02 09:00:05 Upload failed: The remote name could not be resolved",
                "2026-12-02 09:01:00 Upload works again.",
            });
            return f;
        }

        static UpdateManifest Manifest(string version, string sha, RSACryptoServiceProvider key)
        {
            UpdateManifest m = new UpdateManifest();
            m.Version = version;
            m.Sha256 = sha;
            m.Size = 1000;
            m.Blob = UpdateManifest.BlobFor(version);
            m.PublishedUtc = Now.AddDays(-1);
            m.Sign(key);
            return m;
        }

        static AgentCheckLine Find(List<AgentCheckLine> l, string start)
        {
            foreach (AgentCheckLine x in l) if (x.Text.StartsWith(start, StringComparison.Ordinal)) return x;
            return null;
        }

        public static void Run()
        {
            using (RSACryptoServiceProvider key = UpdateKeys.Create())
            using (RSACryptoServiceProvider other = UpdateKeys.Create())
            {
                AgentFacts f = Good(key);
                List<AgentCheckLine> l = AgentCheck.Check(f, Now);
                foreach (AgentCheckLine x in l) T.Check(x.Level == AgentCheckLine.Ok, "agent-check: good device: " + x);
                T.Check(!AgentCheck.Failed(l), "agent-check: exit 0");
                T.Eq(8, l.Count, "agent-check: folder, registry, task, signed version, two links, the last upload and the live view");
                foreach (AgentCheckLine x in l) T.Check(x.Text.IndexOf("SECRETSIG", StringComparison.Ordinal) < 0, "agent-check: no link secret in " + x.Level);

                f = Good(key);
                f.Admin = false;
                T.Check(AgentCheck.Failed(AgentCheck.Check(f, Now)) && AgentCheck.Check(f, Now)[0].Text.StartsWith("Not run as administrator", StringComparison.Ordinal), "agent-check: not elevated fails");

                f = Good(key);
                f.KeyThere = f.ExeThere = false;
                l = AgentCheck.Check(f, Now);
                T.Check(l.Count == 1 && l[0].Text.StartsWith("The agent is not installed", StringComparison.Ordinal), "agent-check: not installed");

                f = Good(key);
                f.DirAces.Add(AceFact.Make("S-1-5-11", "Authenticated Users", true, true, true));
                T.Eq(AgentCheckLine.Fail, AgentCheck.FolderLine(f).Level, "agent-check: a folder users can change fails");
                f = Good(key);
                f.ExeAces = new List<AceFact>(f.ExeAces);
                f.ExeAces.Add(AceFact.Make("S-1-5-21-9-9-9-1001", "CONTOSO\\kiosk", true, false, true));
                T.Check(AgentCheck.FolderLine(f).Text.IndexOf("CONTOSO\\kiosk", StringComparison.Ordinal) >= 0, "agent-check: an exe a user can change fails, with the name");
                f.ExeAces = null;
                T.Eq(AgentCheckLine.Fail, AgentCheck.FolderLine(f).Level, "agent-check: permissions not read fail");

                f = Good(key);
                f.KeyAces.Add(AceFact.Make("S-1-5-32-545", "Users", true, true, false));
                T.Eq(AgentCheckLine.Fail, AgentCheck.KeyLine(f).Level, "agent-check: a key users can read fails");
                f = Good(key);
                f.KeyInherits = true;
                T.Eq(AgentCheckLine.Fail, AgentCheck.KeyLine(f).Level, "agent-check: a key that takes rules from its parent fails");
                f.KeyThere = false;
                T.Eq(AgentCheckLine.Fail, AgentCheck.KeyLine(f).Level, "agent-check: no key fails");

                string exe = Dir + "\\TrackVice.exe";
                f = Good(key);
                f.TaskXml = null;
                T.Eq(AgentCheckLine.Fail, AgentCheck.TaskLine(f).Level, "agent-check: no task fails");
                f.TaskXml = Task("S-1-5-21-9-9-9-1001", exe, "/agent", true, true);
                T.Check(AgentCheck.TaskLine(f).Text.IndexOf("not SYSTEM", StringComparison.Ordinal) >= 0, "agent-check: a task as a user fails");
                f.TaskXml = Task("S-1-5-18", @"C:\Users\Public\TrackVice.exe", "/agent", true, true);
                T.Check(AgentCheck.TaskLine(f).Level == AgentCheckLine.Fail, "agent-check: a task that runs another exe fails");
                f.TaskXml = Task("S-1-5-18", "\"" + exe + "\"", "/agent /no-mask", true, true);
                T.Check(AgentCheck.TaskLine(f).Text.IndexOf("arguments", StringComparison.Ordinal) >= 0, "agent-check: other arguments fail; a quoted path is the same path");
                f.TaskXml = Task("SYSTEM", exe.ToLowerInvariant(), "/agent", false, false);
                string t = AgentCheck.TaskLine(f).Text;
                T.Check(t.IndexOf("startup", StringComparison.Ordinal) >= 0 && t.IndexOf("turned off", StringComparison.Ordinal) >= 0 && t.IndexOf("runs as", StringComparison.Ordinal) < 0, "agent-check: no boot trigger and turned off fail; SYSTEM by name is fine");
                f.TaskXml = "<!DOCTYPE Task [<!ENTITY x SYSTEM \"file:///c:/windows/win.ini\">]><Task>&x;</Task>";
                T.Check(AgentCheck.ParseTask(f.TaskXml) == null, "agent-check: a task with a document type is not read");
                T.Check(AgentCheck.ParseTask(new string('a', AgentCheck.MaxTaskXml + 1)) == null, "agent-check: a long answer is not read");
                T.Check(AgentCheck.ParseTask("<Other/>") == null, "agent-check: not a task");
                f.TaskXml = Task("S-1-5-18", exe, "/agent", true, true).Replace("</Actions>", "<Exec><Command>cmd.exe</Command></Exec></Actions>");
                T.Check(AgentCheck.TaskLine(f).Text.IndexOf("2 actions", StringComparison.Ordinal) >= 0, "agent-check: a second action fails");

                f = Good(key);
                f.ExeSha256 = Hash.Replace('0', 'F');
                T.Check(AgentCheck.HashLine(f).Level == AgentCheckLine.Fail && AgentCheck.HashLine(f).Text.IndexOf("changed after", StringComparison.Ordinal) >= 0, "agent-check: an exe that is not the signed one fails");
                f = Good(key);
                f.Manifest = Manifest("2.2.1", Hash, other);
                T.Eq(AgentCheckLine.Fail, AgentCheck.HashLine(f).Level, "agent-check: a manifest signed with another key fails");
                f.Manifest = Manifest("2.2.1", Hash, key);
                f.Manifest.Blob = "agent/evil.exe";
                T.Eq(AgentCheckLine.Fail, AgentCheck.HashLine(f).Level, "agent-check: a manifest that names another file fails");
                f = Good(key);
                f.Manifest = Manifest("2.3.0", Hash, key);
                T.Eq(AgentCheckLine.Warn, AgentCheck.HashLine(f).Level, "agent-check: a newer published version is a warning");
                f.Manifest = Manifest("2.2.0", Hash, key);
                T.Eq(AgentCheckLine.Warn, AgentCheck.HashLine(f).Level, "agent-check: running newer than published is a warning");
                f.Seen = "2.2.1";
                T.Check(AgentCheck.HashLine(f).Level == AgentCheckLine.Fail && AgentCheck.HashLine(f).Text.IndexOf("older signed file back", StringComparison.Ordinal) >= 0, "agent-check: an older manifest than seen fails");
                f = Good(key);
                f.Manifest = null;
                f.ManifestError = "Could not reach https://contoso.blob.core.windows.net/trackvice-agent/agent/latest.json?sv=1&sig=SECRETSIG";
                AgentCheckLine m = AgentCheck.HashLine(f);
                T.Check(m.Level == AgentCheckLine.Warn && m.Text.IndexOf("SECRETSIG", StringComparison.Ordinal) < 0, "agent-check: a manifest that cannot be read is a warning, without the link's secret");
                f = Good(key);
                f.UpdateKey = null;
                T.Eq(AgentCheckLine.Warn, AgentCheck.HashLine(f).Level, "agent-check: no update key is a warning");

                T.Eq(AgentCheckLine.Fail, AgentCheck.LinkLine("Upload link", null, Now, true).Level, "agent-check: no upload link fails");
                T.Eq(AgentCheckLine.Warn, AgentCheck.LinkLine("Update link", "", Now, false).Level, "agent-check: no update link is a warning");
                T.Eq(AgentCheckLine.Fail, AgentCheck.LinkLine("Upload link", "https://a.blob.core.windows.net/c?se=2026-11-30T00%3A00%3A00Z&sig=x", Now, true).Level, "agent-check: an expired link fails");
                AgentCheckLine soon = AgentCheck.LinkLine("Upload link", "https://a.blob.core.windows.net/c?se=2026-12-12T00%3A00%3A00Z&sig=x", Now, true);
                T.Check(soon.Level == AgentCheckLine.Warn && soon.Text.IndexOf("9 more days", StringComparison.Ordinal) >= 0, "agent-check: a link ending soon is a warning with its days");
                T.Check(AgentCheck.LinkLine("Upload link", "https://a.blob.core.windows.net/c?se=2028-12-02T10%3A00%3A00Z&sig=x", Now, true).Text.IndexOf("731 more days", StringComparison.Ordinal) >= 0, "agent-check: days left");
                T.Eq(AgentCheckLine.Ok, AgentCheck.LinkLine("Upload link", @"\\fs01\TrackVice\Contoso", Now, true).Level, "agent-check: a share has no end");
                T.Eq(AgentCheckLine.Fail, AgentCheck.LinkLine("Upload link", "http://a.blob.core.windows.net/c?se=2030-01-01&sig=x", Now, true).Level, "agent-check: plain http fails");
                T.Eq(AgentCheckLine.Warn, AgentCheck.LinkLine("Upload link", "https://a.blob.core.windows.net/c?sig=x", Now, true).Level, "agent-check: no end date is a warning");

                l = new List<AgentCheckLine>();
                T.Eq(AgentCheckLine.Warn, AgentCheck.UploadLine(new List<string>()).Level, "agent-check: an empty log is a warning");
                T.Eq(AgentCheckLine.Fail, AgentCheck.UploadLine(new List<string>(new string[] { "2026-12-02 09:00:00 First upload done, 12 items.", "2026-12-02 09:10:00 Upload failed: (403) Server failed to authenticate the request. sig=SECRETSIG" })).Level, "agent-check: the last upload failed");
                T.Check(AgentCheck.UploadLine(new List<string>(new string[] { "2026-12-02 09:10:00 Upload failed: sig=SECRETSIG" })).Text.IndexOf("SECRETSIG", StringComparison.Ordinal) < 0, "agent-check: a failure reason is masked");
                T.Check(AgentCheck.UploadLine(new List<string>(new string[] { "2026-12-02 09:00:00 First upload done, 12 items." })).Text.IndexOf("since 2026-12-02 09:00:00", StringComparison.Ordinal) >= 0, "agent-check: the time of the last good upload");

                f = Good(key);
                f.Alert = "http://example.com/hook";
                T.Check(AgentCheck.Failed(AgentCheck.Check(f, Now)), "agent-check: an alert link that is not https fails");
            }

            string dir = Path.Combine(Path.GetTempPath(), "tv-tail-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(dir);
                string log = Path.Combine(dir, "agent.log");
                using (StreamWriter w = new StreamWriter(log))
                    for (int i = 0; i < 20000; i++) w.WriteLine("2026-12-02 09:00:00 line " + i);
                List<string> tail = AgentCheck.Tail(log);
                T.Check(tail.Count > 0 && tail.Count <= AgentCheck.TailLines, "agent-check: the tail is capped");
                T.Check(tail[tail.Count - 2].EndsWith("line 19999", StringComparison.Ordinal), "agent-check: the tail ends with the last line");
                T.Eq(0, AgentCheck.Tail(Path.Combine(dir, "none.log")).Count, "agent-check: no log is an empty tail");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }
    }
}
