namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Runtime.InteropServices;
    using Microsoft.Win32;

    // Where the installed agent keeps its files and settings, and who may change them.
    public static class AgentFiles
    {
        // Program Files of the 64-bit Windows, also when TrackVice runs as a 32-bit process (as .NET Framework runs an
        // AnyCPU program on some ARM64 devices): the install scripts look in $env:ProgramW6432, so both must agree.
        public static string ProgramFilesFor(string w6432, string programFiles)
        {
            return string.IsNullOrWhiteSpace(w6432) ? programFiles : w6432.Trim();
        }

        public static string ProgramFiles
        {
            get { return ProgramFilesFor(Environment.GetEnvironmentVariable("ProgramW6432"), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)); }
        }

        // HKLM as the 64-bit Windows has it, so a 32-bit TrackVice does not write to WOW6432Node, where the install scripts
        // (64-bit PowerShell) and a 64-bit TrackVice do not look. On a 64-bit process this is the same key as before.
        public static RegistryKey Machine()
        {
            try { return RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default); }
            catch (Exception) { return Registry.LocalMachine; }
        }

        // The agent's folder: SYSTEM and administrators may change it, users may only read and run. Program Files gives
        // the same, but a folder made earlier by something else keeps the permissions it had, so they are set here.
        public const string FolderSddl = "D:PAI(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;0x1200a9;;;BU)";

        // The scheduled task: SYSTEM and administrators may change it, signed-in users may only read it.
        public const string TaskSddl = "D:P(A;;FA;;;SY)(A;;FA;;;BA)(A;;FRFX;;;AU)";

        // Sets FolderSddl on the folder. Returns null, or why it could not.
        public static string Lock(string dir)
        {
            try
            {
                System.Security.AccessControl.DirectorySecurity sec = new System.Security.AccessControl.DirectorySecurity();
                sec.SetSecurityDescriptorSddlForm(FolderSddl, System.Security.AccessControl.AccessControlSections.Access);
                Directory.SetAccessControl(dir, sec);
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }

        // ---- removal ----

        // The files the agent makes in its folder. Removal deletes only these, TrackVice.exe and the two folders it
        // makes (Folders), never anything else that someone put there.
        public static readonly string[] Known =
        {
            FileSys.ExeName, "agent.log", "task.xml", FileSys.ExeName + ".old", FileSys.ExeName + ".new",
            AgentUpdate.HelperName, AgentUpdate.TriedFile, AgentUpdate.SeenFile, AgentUpdate.StartedFile, AgentUpdate.FailedFile,
            AgentAlerts.FileName, AgentDiagnostics.StateFile, AgentMdmPack.StateFile
        };

        // The folders the agent makes in its folder: the staged update and the diagnostics being packed.
        public static readonly string[] Folders = { AgentUpdate.StageFolder, AgentDiagnostics.TempFolder };

        // Deletes the agent's files and folder. What cannot be deleted now (TrackVice.exe while it runs) is deleted at the
        // next restart, and the folder with it. Returns those. A link is never followed.
        public static List<string> Remove(IAgentFileOps ops, string dir)
        {
            List<string> later = new List<string>();
            if (ops == null || string.IsNullOrEmpty(dir) || !ops.DirExists(dir) || ops.IsLink(dir)) return later;
            foreach (string sub in Folders)
            {
                string d = Path.Combine(dir, sub);
                if (!ops.DirExists(d) || ops.IsLink(d)) continue;
                foreach (string f in ops.Files(d))
                    if (!ops.TryDelete(f)) later.Add(f);
                if (!ops.TryDeleteDir(d)) later.Add(d);
            }
            foreach (string f in ops.Files(dir))
            {
                if (!IsOurs(Path.GetFileName(f)) || ops.TryDelete(f)) continue;
                // A running exe cannot be deleted, but it can be renamed: TrackVice.exe is then gone at once, so an
                // install before the restart puts a new one in place instead of using the one that is to be deleted.
                string aside = f + DeleteMark + Guid.NewGuid().ToString("N");
                later.Add(ops.TryRename(f, aside) ? aside : f);
            }
            if (!ops.TryDeleteDir(dir)) later.Add(dir);
            foreach (string f in later) ops.DeleteAtRestart(f);
            return later;
        }

        // Put after the name of a file that removal renamed because it was in use.
        public const string DeleteMark = ".delete-";

        public static bool IsOurs(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            foreach (string k in Known) if (string.Equals(name, k, StringComparison.OrdinalIgnoreCase)) return true;
            int at = name.IndexOf(DeleteMark, StringComparison.OrdinalIgnoreCase);
            return at > 0 && IsOurs(name.Substring(0, at));
        }
    }

    // What removal does with files. Faked in tests.
    public interface IAgentFileOps
    {
        bool DirExists(string path);
        bool IsLink(string path);
        List<string> Files(string dir);
        bool TryDelete(string file);
        bool TryDeleteDir(string dir);
        bool TryRename(string from, string to);
        void DeleteAtRestart(string path);
    }

    public sealed class WinAgentFileOps : IAgentFileOps
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool MoveFileEx(string existing, string target, int flags);

        const int DelayUntilReboot = 0x4;

        public bool DirExists(string path)
        {
            return Directory.Exists(path);
        }

        public bool IsLink(string path)
        {
            try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
            catch (Exception) { return true; }
        }

        public List<string> Files(string dir)
        {
            List<string> l = new List<string>();
            try
            {
                foreach (string f in Directory.GetFiles(dir))
                    if (!IsLink(f)) l.Add(f);
            }
            catch (Exception) { }
            return l;
        }

        public bool TryDelete(string file)
        {
            try
            {
                File.SetAttributes(file, FileAttributes.Normal);
                File.Delete(file);
                return !File.Exists(file);
            }
            catch (Exception) { return false; }
        }

        public bool TryDeleteDir(string dir)
        {
            try
            {
                Directory.Delete(dir, false);
                return !Directory.Exists(dir);
            }
            catch (Exception) { return false; }
        }

        public bool TryRename(string from, string to)
        {
            try
            {
                File.Move(from, to);
                return true;
            }
            catch (Exception) { return false; }
        }

        public void DeleteAtRestart(string path)
        {
            try { MoveFileEx(path, null, DelayUntilReboot); }
            catch (Exception) { }
        }
    }
}
