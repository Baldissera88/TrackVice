namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.Text;
    using Microsoft.Win32;

    // Opens logs in LogVice. LogVice takes file paths and event channels ("evt:<channel>") on its command line.
    public static partial class LogViceLink
    {
        public static string ImeFolder
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Microsoft\IntuneManagementExtension\Logs"); }
        }

        public static string ImeLog
        {
            get { return Path.Combine(ImeFolder, "IntuneManagementExtension.log"); }
        }

        // IntuneManagementExtension.log, and AppWorkload.log when it exists (Win32 app installs on newer IME versions).
        public static string[] ImeLogs()
        {
            List<string> list = new List<string>();
            list.Add(ImeLog);
            try
            {
                string work = Path.Combine(ImeFolder, "AppWorkload.log");
                if (File.Exists(work)) list.Add(work);
            }
            catch (Exception) { }
            return list.ToArray();
        }

        public static string Find()
        {
            return Find(ToolGet.LogVice);
        }

        // Where one of the Vice tools is on this PC, or null.
        public static string Find(ToolGet tool)
        {
            string beside = null;
            try { beside = Path.GetDirectoryName(Program.Location); } catch (Exception) { }
            return tool.Find(Prefs.Get(tool.PrefName, null), Program.IsAdmin, InstallDir, AppPath, beside, File.Exists);
        }

        // InstallDir under HKLM\Software\<name>, which the tool's MSI writes.
        static string InstallDir(string name)
        {
            try
            {
                using (RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey k = hklm.OpenSubKey(@"Software\" + name))
                {
                    object dir = k == null ? null : k.GetValue("InstallDir");
                    return dir == null ? null : Convert.ToString(dir);
                }
            }
            catch (Exception) { return null; }
        }

        static string AppPath(string exeName)
        {
            try
            {
                using (RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey k = hklm.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\App Paths\" + exeName))
                {
                    object exe = k == null ? null : k.GetValue(null);
                    return exe == null ? null : Convert.ToString(exe);
                }
            }
            catch (Exception) { return null; }
        }

        public static bool OpenPolicyVice(string exe, string snapshot)
        {
            if (string.IsNullOrEmpty(exe)) return false;
            ProcessStartInfo psi = new ProcessStartInfo(exe, PolicyViceArguments(Theme.SavedName(), snapshot));
            psi.UseShellExecute = false;
            Process.Start(psi);
            return true;
        }

        // The version of a LogVice.exe, or null when it cannot be read.
        public static string VersionOf(string exe)
        {
            return LogViceGet.VersionOf(exe);
        }

        // True when this LogVice.exe knows the line, time, find and theme options.
        public static bool CanJump(string exe)
        {
            return SupportsJump(VersionOf(exe));
        }

        // Opens targets with the theme only. Callers with a place to land in use the overload with a jump.
        public static bool Open(string exe, params string[] targets)
        {
            return Open(exe, null, targets);
        }

        public static bool Open(string exe, LogViceJump jump, string[] targets)
        {
            if (string.IsNullOrEmpty(exe)) return false;
            LogViceJump use = new LogViceJump();
            if (jump != null) { use.Line = jump.Line; use.Time = jump.Time; use.Find = jump.Find; use.Theme = jump.Theme; }
            if (use.Theme == null) use.Theme = Theme.SavedName();
            ProcessStartInfo psi = new ProcessStartInfo(exe, BuildArguments(targets, use, VersionOf(exe)));
            psi.UseShellExecute = false;
            Process.Start(psi);
            return true;
        }
    }
}
