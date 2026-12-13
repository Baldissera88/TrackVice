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
        // An agent of 2.8 or older that ran as a 32-bit process and is not moved yet (Legacy) is read where it is.
        public static RegistryKey Machine()
        {
            if (Legacy)
            {
                RegistryKey old = Machine32();
                if (old != null) return old;
            }
            return Machine64();
        }

        public static RegistryKey Machine64()
        {
            try { return RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default); }
            catch (Exception) { return Registry.LocalMachine; }
        }

        // ---- agents of 2.8 and older that ran as a 32-bit process ----

        // On ARM64, .NET Framework before 4.8.1 (and Windows 10 on ARM) runs TrackVice as a 32-bit process. Up to 2.8 such an
        // agent put itself in Program Files (x86) and its key under WOW6432Node. 2.9 finds it there, moves it to the 64-bit
        // place on its next start or install, and removal deletes both.

        // HKLM as 32-bit programs see it (WOW6432Node), or null on a 32-bit Windows, where there is only one.
        public static RegistryKey Machine32()
        {
            if (!Environment.Is64BitOperatingSystem) return null;
            try { return RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32); }
            catch (Exception) { return null; }
        }

        // Program Files (x86), or null when there is none or it is the same folder as ProgramFiles.
        public static string LegacyProgramFiles
        {
            get
            {
                if (!Environment.Is64BitOperatingSystem) return null;
                return LegacyFolderFor(Environment.GetEnvironmentVariable("ProgramFiles(x86)"), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), ProgramFiles);
            }
        }

        public static string LegacyFolderFor(string x86Variable, string x86Folder, string programFiles)
        {
            string x86 = !string.IsNullOrWhiteSpace(x86Variable) ? x86Variable.Trim() : (x86Folder ?? "").Trim();
            if (x86.Length == 0) return null;
            if (string.Equals(x86.TrimEnd('\\'), (programFiles ?? "").Trim().TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return null;
            return x86;
        }

        // The agent is one of those: only its key under WOW6432Node has an upload link.
        public static bool LegacyFor(bool is64BitWindows, bool keyThere, bool oldKeyThere)
        {
            return is64BitWindows && !keyThere && oldKeyThere;
        }

        static bool? legacy;

        // Found once per process; set to false once the agent is moved.
        public static bool Legacy
        {
            get
            {
                if (!legacy.HasValue)
                {
                    bool found = false;
                    try { found = LegacyFor(Environment.Is64BitOperatingSystem, HasUpload(Machine64()), HasUpload(Machine32())); }
                    catch (Exception) { found = false; }
                    legacy = found;
                }
                return legacy.Value;
            }
            set { legacy = value; }
        }

        // The agent's key with its upload link is there, in either view. False once the agent is removed.
        public static bool KeyThere()
        {
            foreach (RegistryKey v in Views())
            {
                try { if (HasUpload(v)) return true; }
                catch (Exception) { return true; }
            }
            return false;
        }

        static bool HasUpload(RegistryKey hklm)
        {
            if (hklm == null) return false;
            using (hklm)
            using (RegistryKey k = hklm.OpenSubKey(Agent.Key, false))
                return k != null && !string.IsNullOrWhiteSpace(k.GetValue("Upload") as string);
        }

        // Both views of HKLM, the 64-bit one first. The caller disposes them.
        public static List<RegistryKey> Views()
        {
            List<RegistryKey> l = new List<RegistryKey>();
            l.Add(Machine64());
            RegistryKey old = Machine32();
            if (old != null) l.Add(old);
            return l;
        }

        // The agent's folder in Program Files, and the one in Program Files (x86) where there is one.
        public static List<string> InstallDirs(string programFiles, string legacyProgramFiles)
        {
            List<string> l = new List<string>();
            if (!string.IsNullOrEmpty(programFiles)) l.Add(Path.Combine(programFiles, FolderName));
            if (!string.IsNullOrEmpty(legacyProgramFiles))
            {
                string old = Path.Combine(legacyProgramFiles, FolderName);
                if (l.Count == 0 || !string.Equals(l[0], old, StringComparison.OrdinalIgnoreCase)) l.Add(old);
            }
            return l;
        }

        public const string FolderName = "TrackVice Agent";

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
            AgentAlerts.FileName, AgentDiagnostics.StateFile, AgentMdmPack.StateFile, AgentRemoval.AskFile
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

    // Moves an agent of 2.8 or older that ran as a 32-bit process (AgentFiles.Legacy) from Program Files (x86) and
    // WOW6432Node to the 64-bit place, keeping its upload link, session and state. When a step fails, what was made in
    // the new place is taken back and the agent goes on where it is; the next start tries again.
    public static class AgentMove
    {
        public enum Result { NotNeeded, Moved, Kept }

        // The files carried over. TrackVice.exe is copied too; the update's backup and helper are not.
        public static readonly string[] Carried =
        {
            "agent.log", AgentUpdate.TriedFile, AgentUpdate.SeenFile, AgentUpdate.FailedFile,
            AgentAlerts.FileName, AgentDiagnostics.StateFile, AgentMdmPack.StateFile
        };

        public static Result Run(IAgentMoveOps ops, bool legacy, string oldDir, string newDir, Action<string> log)
        {
            if (!legacy || ops == null || string.IsNullOrEmpty(oldDir) || string.IsNullOrEmpty(newDir) || string.Equals(oldDir, newDir, StringComparison.OrdinalIgnoreCase)) return Result.NotNeeded;
            // A 2.9 update helper may still wait in the old folder for this version to start: the move waits for the next start.
            if (ops.HelperRuns(oldDir))
            {
                Say(log, "The agent is in " + oldDir + ", where 32-bit TrackVice 2.8 or older put it. The update helper still runs there, so it is moved to " + newDir + " at the next start.");
                return Result.Kept;
            }
            string why = ops.CopyKeys();
            if (why == null)
            {
                why = ops.CopyFiles(oldDir, newDir);
                if (why == null) why = ops.CreateTask(Path.Combine(newDir, FileSys.ExeName));
            }
            if (why != null)
            {
                ops.DeleteNewKeys();
                ops.RemoveDir(newDir);
                Say(log, "The agent stays in " + oldDir + " and its key under WOW6432Node: it could not be moved to " + newDir + " (" + why + "). It works there; the next start tries again.");
                return Result.Kept;
            }
            ops.DeleteOldKeys();
            ops.RemoveDir(oldDir);
            Say(log, "The agent is moved from " + oldDir + " and WOW6432Node, where 32-bit TrackVice 2.8 or older put it, to " + newDir + ". Its upload link, session and settings are kept.");
            return Result.Moved;
        }

        static void Say(Action<string> log, string text)
        {
            if (log != null) log(text);
        }
    }

    // What moving an old agent does to the device. Faked in tests.
    public interface IAgentMoveOps
    {
        // True when the update helper still runs from the folder.
        bool HelperRuns(string dir);
        // Copies the agent's keys from WOW6432Node to the 64-bit view, readable for administrators and SYSTEM only. Null, or why not.
        string CopyKeys();
        // Deletes what CopyKeys made.
        void DeleteNewKeys();
        void DeleteOldKeys();
        // Copies TrackVice.exe and AgentMove.Carried to the new folder, made with AgentFiles.FolderSddl. Null, or why not.
        string CopyFiles(string fromDir, string toDir);
        // Registers the scheduled task again for the exe. Null, or why not.
        string CreateTask(string exe);
        // Deletes the agent's files and the folder (AgentFiles.Remove).
        void RemoveDir(string dir);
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
