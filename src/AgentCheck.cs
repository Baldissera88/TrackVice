namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Globalization;
    using System.IO;
    using System.Text;
    using System.Xml;

    // One line of /agent-check.
    public sealed class AgentCheckLine
    {
        public const string Ok = "OK", Warn = "WARN", Fail = "FAIL";
        public string Level = Ok, Text = "";

        public static AgentCheckLine Make(string level, string text)
        {
            AgentCheckLine l = new AgentCheckLine();
            l.Level = level;
            l.Text = text ?? "";
            return l;
        }

        public override string ToString()
        {
            return Level.PadRight(5) + Text;
        }
    }

    // What /agent-check reads on the device. The command fills it from Windows (AgentProbe.Read); the tests by hand.
    public sealed class AgentFacts
    {
        public bool Admin;
        public bool KeyThere;
        public string InstallDir = "";
        public bool DirThere, ExeThere;
        // Null when they could not be read.
        public List<AceFact> DirAces, ExeAces, KeyAces;
        public bool KeyInherits;
        // The task as schtasks exports it, or null when there is no task.
        public string TaskXml;
        public string ExeVersion, ExeSha256;
        // From the agent's registry key.
        public string Upload, UpdateKey, UpdateLink, Alert, Version;
        // agent/latest.json from the update location, or the reason it could not be read.
        public UpdateManifest Manifest;
        public string ManifestError;
        // The highest signed version the agent saw (update-seen.txt), or null.
        public string Seen;
        // The last lines of agent.log, oldest first.
        public List<string> LogTail = new List<string>();
        // The live view: agent/live.json as the agent keeps it, the source of its device ID, its last write, and
        // whether it gave way to a newer deployment. LiveFile: agent/live.json read now, null when it is not there.
        public string LiveJson, LiveSource, LiveLast, LiveYielded;
        public byte[] LiveFile;
        public string LiveFileError;
        public bool LiveFileRead;
    }

    // TrackVice.exe /agent-check: a short read-only check of the installed agent for administrators and the owner's
    // tests on Windows. Prints one OK, WARN or FAIL line per check and exits 0, or 1 when a line failed.
    public static class AgentCheck
    {
        // A link that ends within this many days is worth a warning: the agent stays at most 30 days.
        public const int LinkWarnDays = 30;
        public const int MaxTaskXml = 64 * 1024, TailLines = 400;
        public const long MaxTailBytes = 256 * 1024;

        public static List<AgentCheckLine> Check(AgentFacts f, DateTime nowUtc)
        {
            List<AgentCheckLine> l = new List<AgentCheckLine>();
            if (!f.Admin) l.Add(AgentCheckLine.Make(AgentCheckLine.Fail, "Not run as administrator: the agent's registry key can only be read by administrators and SYSTEM. Run it again from an elevated prompt."));
            if (!f.KeyThere && !f.ExeThere)
            {
                l.Add(AgentCheckLine.Make(AgentCheckLine.Fail, "The agent is not installed: no HKLM\\" + Agent.Key + " and no " + Path.Combine(f.InstallDir, FileSys.ExeName) + "."));
                return l;
            }
            l.Add(FolderLine(f));
            l.Add(KeyLine(f));
            l.Add(TaskLine(f));
            l.Add(HashLine(f));
            l.Add(LinkLine("Upload link", f.Upload, nowUtc, true));
            if (!string.IsNullOrEmpty(f.UpdateLink)) l.Add(LinkLine("Update link", f.UpdateLink, nowUtc, false));
            if (!string.IsNullOrEmpty(f.Alert))
            {
                string p = AlertSender.Problem(f.Alert);
                l.Add(p == null ? AgentCheckLine.Make(AgentCheckLine.Ok, "Alert link: an https address.") : AgentCheckLine.Make(AgentCheckLine.Fail, "Alert link: " + p));
            }
            l.Add(UploadLine(f.LogTail));
            l.Add(LiveLine(f, nowUtc));
            return l;
        }

        // Live view: on or off, when its settings were published, where the device ID comes from, the last write and
        // whether a newer deployment on this device took the live view over.
        public static AgentCheckLine LiveLine(AgentFacts f, DateTime nowUtc)
        {
            if (string.IsNullOrEmpty(f.UpdateKey) || string.IsNullOrEmpty(f.UpdateLink))
                return AgentCheckLine.Make(AgentCheckLine.Ok, "Live view: off. The agent has no update signature and link, so it has no signed " + LiveViewSettings.Name + " to follow.");
            if (f.LiveFileRead && f.LiveFile == null && f.LiveFileError == null)
                return AgentCheckLine.Make(AgentCheckLine.Ok, "Live view: off. There is no " + LiveViewSettings.Name + " where the agent reads its updates.");
            LiveViewSettings s = null;
            string why = null;
            if (f.LiveFile != null) why = LiveViewSettings.Refuse(f.LiveFile, f.UpdateKey, DateTime.MinValue, f.UpdateLink, f.Upload, nowUtc, out s);
            else if (!string.IsNullOrEmpty(f.LiveJson)) why = LiveViewSettings.Refuse(Encoding.UTF8.GetBytes(f.LiveJson), f.UpdateKey, DateTime.MinValue, f.UpdateLink, f.Upload, nowUtc, out s);
            else if (f.LiveFileError != null) why = LiveViewSettings.Name + " could not be read: " + f.LiveFileError;
            else return AgentCheckLine.Make(AgentCheckLine.Ok, "Live view: off. The agent has no live view settings.");
            if (s == null) return AgentCheckLine.Make(AgentCheckLine.Warn, "Live view: not followed. " + Plain(why));
            string published = "settings published " + LiveViewSettings.Time(s.PublishedUtc);
            if (!s.On) return AgentCheckLine.Make(AgentCheckLine.Ok, "Live view: turned off for this customer (" + published + ").");
            string src = string.IsNullOrEmpty(f.LiveSource) ? "not known yet" : f.LiveSource;
            string last = string.IsNullOrEmpty(f.LiveLast) ? "no write yet" : "last write " + Plain(f.LiveLast);
            bool yielded = f.LiveYielded == "1";
            string text = "Live view: on, " + published + ", device ID from " + src + ", " + last + ", yielded " + (yielded ? "yes (a newer deployment on this device writes it)" : "no") + ".";
            bool bad = !string.IsNullOrEmpty(f.LiveLast) && !f.LiveLast.StartsWith("written", StringComparison.Ordinal);
            return AgentCheckLine.Make(bad ? AgentCheckLine.Warn : AgentCheckLine.Ok, text);
        }

        public static bool Failed(List<AgentCheckLine> l)
        {
            foreach (AgentCheckLine x in l) if (x.Level == AgentCheckLine.Fail) return true;
            return false;
        }

        // The folder and TrackVice.exe: only SYSTEM, administrators and TrustedInstaller may change them.
        public static AgentCheckLine FolderLine(AgentFacts f)
        {
            if (!f.DirThere || !f.ExeThere) return AgentCheckLine.Make(AgentCheckLine.Fail, "Folder: " + Path.Combine(f.InstallDir, FileSys.ExeName) + " is missing.");
            if (f.DirAces == null || f.ExeAces == null) return AgentCheckLine.Make(AgentCheckLine.Fail, "Folder: the permissions of " + f.InstallDir + " could not be read.");
            List<string> w = AclFacts.OthersWhoWrite(f.DirAces, null);
            foreach (string n in AclFacts.OthersWhoWrite(f.ExeAces, null)) if (!w.Contains(n)) w.Add(n);
            if (w.Count > 0) return AgentCheckLine.Make(AgentCheckLine.Fail, "Folder: " + AclFacts.Names(w) + " may change " + f.InstallDir + ", which SYSTEM runs from.");
            return AgentCheckLine.Make(AgentCheckLine.Ok, "Folder: only SYSTEM and administrators can change " + f.InstallDir + ".");
        }

        // The registry key holds the links: readable by SYSTEM and administrators only, and not taking rules from its parent.
        public static AgentCheckLine KeyLine(AgentFacts f)
        {
            string key = "HKLM\\" + Agent.Key;
            if (!f.KeyThere) return AgentCheckLine.Make(AgentCheckLine.Fail, "Registry: " + key + " is missing. The agent has no upload link.");
            if (f.KeyAces == null) return AgentCheckLine.Make(AgentCheckLine.Fail, "Registry: the permissions of " + key + " could not be read.");
            List<string> r = AclFacts.OthersWhoRead(f.KeyAces, null);
            if (r.Count > 0) return AgentCheckLine.Make(AgentCheckLine.Fail, "Registry: " + AclFacts.Names(r) + " may read or change " + key + ", which holds the upload link.");
            if (f.KeyInherits) return AgentCheckLine.Make(AgentCheckLine.Fail, "Registry: " + key + " takes permissions from its parent key. Install the agent again to lock it.");
            return AgentCheckLine.Make(AgentCheckLine.Ok, "Registry: " + key + " can be read by SYSTEM and administrators only.");
        }

        // The task runs TrackVice.exe /agent from the agent's folder as SYSTEM, at startup.
        public static AgentCheckLine TaskLine(AgentFacts f)
        {
            if (string.IsNullOrEmpty(f.TaskXml)) return AgentCheckLine.Make(AgentCheckLine.Fail, "Task: there is no scheduled task \"" + Agent.TaskName + "\".");
            TaskFacts t = ParseTask(f.TaskXml);
            if (t == null) return AgentCheckLine.Make(AgentCheckLine.Fail, "Task: the definition of \"" + Agent.TaskName + "\" could not be read.");
            string exe = Path.Combine(f.InstallDir, FileSys.ExeName);
            List<string> wrong = new List<string>();
            if (!string.Equals(t.UserId, AclFacts.SystemSid, StringComparison.OrdinalIgnoreCase) && !string.Equals(t.UserId, "SYSTEM", StringComparison.OrdinalIgnoreCase) && !string.Equals(t.UserId, "NT AUTHORITY\\SYSTEM", StringComparison.OrdinalIgnoreCase))
                wrong.Add("it runs as " + Show(t.UserId) + ", not SYSTEM");
            if (!SamePath(t.Command, exe)) wrong.Add("it runs " + Show(t.Command) + ", not " + exe);
            if (t.Arguments.Trim() != "/agent") wrong.Add("its arguments are " + Show(t.Arguments) + ", not /agent");
            if (t.Actions != 1) wrong.Add("it has " + t.Actions + " actions, not 1");
            if (!t.Boot) wrong.Add("it does not start at startup");
            if (!t.Enabled) wrong.Add("it is turned off");
            if (wrong.Count > 0) return AgentCheckLine.Make(AgentCheckLine.Fail, "Task: " + string.Join("; ", wrong.ToArray()) + ".");
            return AgentCheckLine.Make(AgentCheckLine.Ok, "Task: runs " + exe + " /agent as SYSTEM at startup.");
        }

        static string Show(string s)
        {
            string c = Txt.Short(Txt.Clean(s ?? "", 300, false) ?? "", 120);
            return c.Length == 0 ? "nothing" : "\"" + c + "\"";
        }

        static bool SamePath(string a, string b)
        {
            string x = (a ?? "").Trim().Trim('"').Replace('/', '\\').TrimEnd('\\');
            string y = (b ?? "").Trim().Trim('"').Replace('/', '\\').TrimEnd('\\');
            return x.Length > 0 && string.Equals(x, y, StringComparison.OrdinalIgnoreCase);
        }

        public sealed class TaskFacts
        {
            public string UserId = "", Command = "", Arguments = "";
            public int Actions;
            public bool Boot, Enabled = true;
        }

        // The parts of a task definition the check needs. Null when it is not one: too long, with a document type, or not XML.
        public static TaskFacts ParseTask(string xml)
        {
            if (string.IsNullOrEmpty(xml) || xml.Length > MaxTaskXml) return null;
            try
            {
                XmlDocument d = new XmlDocument();
                d.XmlResolver = null;
                XmlReaderSettings set = new XmlReaderSettings();
                set.DtdProcessing = DtdProcessing.Prohibit;
                set.XmlResolver = null;
                using (XmlReader r = XmlReader.Create(new StringReader(xml.Trim().TrimStart('﻿')), set)) d.Load(r);
                if (d.DocumentElement == null || d.DocumentElement.LocalName != "Task") return null;
                TaskFacts t = new TaskFacts();
                t.UserId = Text(d, "//*[local-name()='Principals']/*[local-name()='Principal']/*[local-name()='UserId']");
                XmlNodeList execs = d.SelectNodes("//*[local-name()='Actions']/*");
                t.Actions = execs.Count;
                t.Command = Text(d, "//*[local-name()='Actions']/*[local-name()='Exec']/*[local-name()='Command']");
                t.Arguments = Text(d, "//*[local-name()='Actions']/*[local-name()='Exec']/*[local-name()='Arguments']");
                XmlNode boot = d.SelectSingleNode("//*[local-name()='Triggers']/*[local-name()='BootTrigger']");
                t.Boot = boot != null && !string.Equals(Text(boot, "*[local-name()='Enabled']"), "false", StringComparison.OrdinalIgnoreCase);
                t.Enabled = !string.Equals(Text(d, "/*[local-name()='Task']/*[local-name()='Settings']/*[local-name()='Enabled']"), "false", StringComparison.OrdinalIgnoreCase);
                return t;
            }
            catch (Exception) { return null; }
        }

        static string Text(XmlNode n, string xpath)
        {
            XmlNode x = n.SelectSingleNode(xpath);
            return x == null ? "" : x.InnerText.Trim();
        }

        // TrackVice.exe against agent/latest.json, signed with the update key the agent was installed with.
        public static AgentCheckLine HashLine(AgentFacts f)
        {
            if (string.IsNullOrEmpty(f.UpdateKey) || string.IsNullOrEmpty(f.UpdateLink))
                return AgentCheckLine.Make(AgentCheckLine.Warn, "Signed version: the agent has no " + (string.IsNullOrEmpty(f.UpdateKey) ? "update signature" : "update link") + ", so self-update is off and the exe cannot be compared with a signed agent/latest.json.");
            if (f.Manifest == null)
                return AgentCheckLine.Make(AgentCheckLine.Warn, "Signed version: agent/latest.json could not be read" + (string.IsNullOrEmpty(f.ManifestError) ? "." : ": " + Plain(f.ManifestError)));
            string problem = f.Manifest.Problem();
            bool signed = problem == null && Verifies(f.Manifest, f.UpdateKey);
            if (!signed)
                return AgentCheckLine.Make(AgentCheckLine.Fail, "Signed version: agent/latest.json is not signed with the update signature of this agent" + (problem != null ? " (" + problem + ")" : "") + ". The agent does not install it.");
            if (!string.IsNullOrEmpty(f.Seen) && SemVer.IsValid(f.Seen) && SemVer.Compare(f.Manifest.Version, f.Seen) < 0)
                return AgentCheckLine.Make(AgentCheckLine.Fail, "Signed version: agent/latest.json names " + f.Manifest.Version + ", older than " + f.Seen + " the agent saw there before. Someone put an older signed file back; run Update the agents again.");
            string have = f.ExeVersion ?? "";
            if (!SemVer.IsValid(have)) return AgentCheckLine.Make(AgentCheckLine.Warn, "Signed version: the version of the installed exe could not be read.");
            int c = SemVer.Compare(have, f.Manifest.Version);
            if (c == 0)
            {
                if (string.Equals(f.ExeSha256 ?? "", f.Manifest.Sha256 ?? "", StringComparison.OrdinalIgnoreCase))
                    return AgentCheckLine.Make(AgentCheckLine.Ok, "Signed version: TrackVice.exe " + have + " has the SHA-256 that agent/latest.json signs.");
                return AgentCheckLine.Make(AgentCheckLine.Fail, "Signed version: TrackVice.exe is " + have + " but its SHA-256 " + Short(f.ExeSha256) + " is not the signed " + Short(f.Manifest.Sha256) + ". It was changed after it was installed.");
            }
            if (c < 0) return AgentCheckLine.Make(AgentCheckLine.Warn, "Signed version: " + f.Manifest.Version + " is there, the agent runs " + have + ". It updates within 6 hours of its next check.");
            return AgentCheckLine.Make(AgentCheckLine.Warn, "Signed version: the agent runs " + have + ", newer than " + f.Manifest.Version + " in the update location. It was installed from elsewhere; run Update the agents with this version.");
        }

        static bool Verifies(UpdateManifest m, string key)
        {
            try { return m.Verify(key); }
            catch (Exception) { return false; }
        }

        static string Short(string hash)
        {
            string h = hash ?? "";
            return h.Length > 12 ? h.Substring(0, 12) + "..." : h;
        }

        // When a link stops working, from its own end date. A link with a stored access policy keeps its end in the
        // storage, which this check cannot read; a share or a web server token has none.
        public static AgentCheckLine LinkLine(string what, string link, DateTime nowUtc, bool required)
        {
            if (string.IsNullOrEmpty(link))
                return AgentCheckLine.Make(required ? AgentCheckLine.Fail : AgentCheckLine.Warn, what + ": none is saved.");
            string l = link.Trim();
            if (l.StartsWith("\\\\", StringComparison.Ordinal)) return AgentCheckLine.Make(AgentCheckLine.Ok, what + ": a file share, with no end date.");
            if (ReceiverStore.IsReceiver(l)) return AgentCheckLine.Make(AgentCheckLine.Ok, what + ": your own web server; the token works until it is changed there.");
            if (!l.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return AgentCheckLine.Make(AgentCheckLine.Fail, what + ": not an https address.");
            string se = Query(l, "se"), si = Query(l, "si");
            DateTime end;
            if (se != null && DateTime.TryParse(se, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out end))
            {
                double days = (end - nowUtc).TotalDays;
                string day = end.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);
                if (days <= 0) return AgentCheckLine.Make(AgentCheckLine.Fail, what + ": stopped working on " + day + ".");
                if (days < LinkWarnDays) return AgentCheckLine.Make(AgentCheckLine.Warn, what + ": works until " + day + ", " + Math.Max(1, (int)days) + " more days.");
                return AgentCheckLine.Make(AgentCheckLine.Ok, what + ": works until " + day + ", " + (int)days + " more days.");
            }
            if (si != null) return AgentCheckLine.Make(AgentCheckLine.Ok, what + ": signed with the access policy " + Txt.Short(si, 40) + "; its end date is kept in the storage (Check my setup on the admin's PC shows it).");
            return AgentCheckLine.Make(AgentCheckLine.Warn, what + ": its end date could not be read.");
        }

        static string Query(string link, string key)
        {
            int q = link.IndexOf('?');
            if (q < 0) return null;
            foreach (string p in link.Substring(q + 1).Split('&'))
                if (p.StartsWith(key + "=", StringComparison.Ordinal))
                {
                    try { return Uri.UnescapeDataString(p.Substring(key.Length + 1)); }
                    catch (Exception) { return null; }
                }
            return null;
        }

        // The last upload, from agent.log: the newest of "First upload done", "Upload works again" and "Upload failed".
        public static AgentCheckLine UploadLine(List<string> tail)
        {
            string last = null, when = "";
            bool failed = false, started = false;
            if (tail != null)
                foreach (string line in tail)
                {
                    if (line == null) continue;
                    int at = line.IndexOf("Upload failed: ", StringComparison.Ordinal);
                    if (at >= 0) { failed = true; last = line.Substring(at + 15); when = Stamp(line); continue; }
                    if (line.IndexOf("First upload done", StringComparison.Ordinal) >= 0 || line.IndexOf("Upload works again", StringComparison.Ordinal) >= 0) { failed = false; last = ""; when = Stamp(line); continue; }
                    if (line.IndexOf(" started, session ", StringComparison.Ordinal) >= 0) started = true;
                }
            if (last == null)
                return AgentCheckLine.Make(AgentCheckLine.Warn, started ? "Last upload: agent.log has no upload yet." : "Last upload: agent.log says nothing about uploads.");
            if (failed) return AgentCheckLine.Make(AgentCheckLine.Fail, "Last upload: failed" + (when.Length > 0 ? " at " + when : "") + ": " + Plain(last));
            return AgentCheckLine.Make(AgentCheckLine.Ok, "Last upload: works" + (when.Length > 0 ? " (since " + when + ")" : "") + ".");
        }

        static string Stamp(string line)
        {
            DateTime t;
            return line.Length >= 19 && DateTime.TryParseExact(line.Substring(0, 19), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) ? line.Substring(0, 19) : "";
        }

        // A reason as it is printed: one line, cut, with links and secrets hidden.
        static string Plain(string s)
        {
            return SetupCheck.Plain(Secrets.Mask(s ?? ""));
        }

        // The last lines of a log, read from its end only.
        public static List<string> Tail(string path)
        {
            List<string> l = new List<string>();
            try
            {
                if (!File.Exists(path)) return l;
                using (FileStream s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    long from = Math.Max(0, s.Length - MaxTailBytes);
                    s.Seek(from, SeekOrigin.Begin);
                    byte[] b = new byte[s.Length - from];
                    int n = 0, got;
                    while (n < b.Length && (got = s.Read(b, n, b.Length - n)) > 0) n += got;
                    string[] lines = Encoding.UTF8.GetString(b, 0, n).Split('\n');
                    for (int i = Math.Max(from > 0 ? 1 : 0, lines.Length - TailLines); i < lines.Length; i++) l.Add(lines[i].TrimEnd('\r'));
                }
            }
            catch (Exception) { }
            return l;
        }

        // /agent-check.
        public static int Cli(Action<string> write)
        {
            AgentFacts f = AgentProbe.Read();
            List<AgentCheckLine> lines = Check(f, DateTime.UtcNow);
            write("TrackVice " + Program.Version + " agent check on " + Environment.MachineName + ", read only");
            foreach (AgentCheckLine l in lines) write(l.ToString());
            bool bad = Failed(lines);
            write(bad ? "Result: FAIL" : "Result: OK");
            return bad ? 1 : 0;
        }
    }

    // Reads the installed agent from Windows for /agent-check. Nothing is written.
    public static class AgentProbe
    {
        public static AgentFacts Read()
        {
            AgentFacts f = new AgentFacts();
            f.Admin = Program.IsAdmin;
            f.InstallDir = Agent.InstallDir;
            string exe = Path.Combine(f.InstallDir, FileSys.ExeName);
            f.DirThere = Directory.Exists(f.InstallDir);
            f.ExeThere = File.Exists(exe);
            if (f.DirThere) f.DirAces = AclFacts.OfPath(f.InstallDir, true);
            if (f.ExeThere)
            {
                f.ExeAces = AclFacts.OfPath(exe, false);
                f.ExeVersion = SemVer.OfFile(exe);
                f.ExeSha256 = Sha256(exe);
            }
            bool inherits;
            f.KeyAces = AclFacts.OfMachineKey(Agent.Key, out inherits);
            f.KeyInherits = inherits;
            try
            {
                using (Microsoft.Win32.RegistryKey m = AgentFiles.Machine())
                using (Microsoft.Win32.RegistryKey k = m.OpenSubKey(Agent.Key, false))
                {
                    f.KeyThere = k != null;
                    if (k != null)
                    {
                        f.Upload = k.GetValue("Upload") as string;
                        f.UpdateKey = k.GetValue("UpdateKey") as string;
                        f.UpdateLink = k.GetValue("UpdateLink") as string;
                        f.Alert = k.GetValue("Alert") as string;
                        f.Version = k.GetValue("Version") as string;
                        f.LiveJson = k.GetValue(LiveViewWriter.RegJson) as string;
                        f.LiveSource = k.GetValue(LiveViewWriter.RegSource) as string;
                        f.LiveLast = k.GetValue(LiveViewWriter.RegLast) as string;
                        f.LiveYielded = k.GetValue(LiveViewWriter.RegYielded) as string;
                    }
                }
            }
            catch (Exception) { f.KeyThere = f.KeyAces != null; }
            f.TaskXml = TaskXml();
            if (!string.IsNullOrEmpty(f.UpdateLink) && !string.IsNullOrEmpty(f.UpdateKey))
            {
                try { f.Manifest = UpdateManifest.Parse(UpdateSource.Open(f.UpdateLink).Get(UpdateManifest.Name, UpdateManifest.MaxJson)); }
                catch (Exception ex) { f.ManifestError = ex.Message; }
            }
            if (!string.IsNullOrEmpty(f.UpdateLink) && !string.IsNullOrEmpty(f.UpdateKey))
            {
                f.LiveFileRead = true;
                try { f.LiveFile = UpdateSource.Open(f.UpdateLink).Get(LiveViewSettings.Name, LiveViewContract.MaxSettings); }
                catch (StoreMissingException) { f.LiveFile = null; }
                catch (Exception ex) { f.LiveFileError = ex.Message; }
            }
            try
            {
                string seen = Path.Combine(f.InstallDir, AgentUpdate.SeenFile);
                if (File.Exists(seen) && new FileInfo(seen).Length <= 256) f.Seen = File.ReadAllText(seen).Trim();
            }
            catch (Exception) { }
            f.LogTail = AgentCheck.Tail(Path.Combine(f.InstallDir, "agent.log"));
            return f;
        }

        static string Sha256(string path)
        {
            try
            {
                using (System.Security.Cryptography.SHA256 h = System.Security.Cryptography.SHA256.Create())
                using (FileStream s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    return BitConverter.ToString(h.ComputeHash(s)).Replace("-", "");
            }
            catch (Exception) { return null; }
        }

        // schtasks /Query /XML, from the system folder. Null when there is no task or it cannot be read.
        static string TaskXml()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), "/Query /TN \"" + Agent.TaskName + "\" /XML");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.WorkingDirectory = Environment.SystemDirectory;
                using (Process p = Process.Start(psi))
                {
                    System.Threading.Tasks.Task<string> err = p.StandardError.ReadToEndAsync();
                    char[] buf = new char[AgentCheck.MaxTaskXml + 1];
                    int n = 0, got;
                    while (n < buf.Length && (got = p.StandardOutput.Read(buf, n, buf.Length - n)) > 0) n += got;
                    if (!p.WaitForExit(30000)) { try { p.Kill(); } catch (Exception) { } return null; }
                    GC.KeepAlive(err);
                    return p.ExitCode == 0 && n > 0 && n <= AgentCheck.MaxTaskXml ? new string(buf, 0, n) : null;
                }
            }
            catch (Exception) { return null; }
        }
    }
}
