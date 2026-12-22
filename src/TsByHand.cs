namespace TrackVice
{
    using System;
    using System.Collections.Generic;

    // A PC that cannot reach the site adds the two steps by hand in the SCCM console. The package for them needs
    // TrackVice.exe and, for a customer with a customer code, the file the command of the steps names. This writes both
    // into a folder the person picks, so the by-hand way needs no other window.
    public static class TsByHandFiles
    {
        public const string Button = "Save the package files\u2026";
        public const string Title = "This PC cannot reach the site?";

        // The row above I add the steps by hand: the whole by-hand way, in order.
        public static string RowText(bool share)
        {
            string files = share ? "TrackVice.exe" : "TrackVice.exe and the file with the customer code";
            return "1. Save the package files puts " + files + " in a folder you pick. "
                + "2. In the SCCM console, make a package named " + TsAgentPackage.Name + " with that folder as its source, without a program, and send it to the distribution points. "
                + "3. Add the two steps with the command above. 4. Choose I add the steps by hand.";
        }

        // Writes the files into the folder, over older ones, and returns their names. Throws SetupException with what is wrong.
        public static List<string> Save(ITsFiles files, string folder, TsAgentTarget target)
        {
            if (files == null || target == null) throw new SetupException("Nothing to save.");
            if (target.Problem != null) throw new SetupException(target.Problem);
            string f = (folder ?? "").Trim();
            if (f.Length == 0 || !files.FolderExists(f)) throw new SetupException("TrackVice cannot open the folder " + f + ".");
            string exe = files.RunningExe;
            if (string.IsNullOrEmpty(exe)) throw new SetupException("TrackVice cannot find its own file to copy.");
            string code = target.IsShare ? null : target.Code;
            if (code != null && code.Length == 0) code = null;
            if (code != null && !TsAgentPackage.SafeCode(code)) throw new SetupException("The customer code has characters a customer code never has. Nothing was saved.");
            List<string> names = new List<string>();
            try
            {
                files.CopyExe(exe, f);
                names.Add(FileSys.ExeName);
                if (code != null)
                {
                    string name = TsAgentPackage.CodeFileName(code);
                    files.WriteText(f, name, code + "\r\n");
                    names.Add(name);
                }
            }
            catch (SetupException) { throw; }
            catch (Exception ex) { throw new SetupException("Could not save to " + f + ": " + ex.Message); }
            return names;
        }

        // What the window says after Save.
        public static string Said(List<string> names, string folder)
        {
            if (names == null || names.Count == 0) return "Nothing was saved.";
            string t = "Saved " + string.Join(" and ", names.ToArray()) + " in " + folder + ".";
            if (names.Count > 1) t += " " + names[1] + " holds the customer code: keep the folder where only administrators can read it.";
            return t;
        }
    }
}
