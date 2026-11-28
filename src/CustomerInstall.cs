namespace TrackVice
{
    using System;
    using System.IO;
    using System.Text;
    using System.Text.RegularExpressions;

    // /customer <code> for /agent-install and /agent-start: the same as /upload, /alert, /keep, /max-days, /update-key
    // and /update with the values in the code, and /auto-timezone when the code has it. The agent then updates itself from the agent container.
    public static class CustomerInstall
    {
        public static void Apply(AgentOptions o, string code)
        {
            CustomerCode c = CustomerCode.Parse(code);
            string problem = c.Problem();
            if (problem != null) throw new ArgumentException(problem);
            o.Upload = c.Upload;
            o.Alert = string.IsNullOrWhiteSpace(c.Alert) ? null : c.Alert;
            o.KeepHours = c.KeepHours;
            o.MaxDays = c.MaxDays;
            o.UpdateKey = c.Key;
            o.UpdateLink = c.Agent;
            o.CustomerName = string.IsNullOrWhiteSpace(c.Name) ? null : c.Name.Trim();
            o.AutoTimeZone = c.AutoTimeZone;
        }

        // /customer-file <name>: the customer code from a file next to TrackVice.exe, as the package of the task sequence
        // steps holds it. A command line of a step is written to smsts.log, which every user of the device can read; the
        // file is in the package, as TrackVice.exe is. Only a plain name is taken, never a path: whoever can change a file in
        // the folder of the exe can change the exe itself, so the code is as trusted as the program that reads it.
        public const int MaxFileBytes = 64 * 1024;
        static readonly Regex RxFileName = new Regex(@"^[A-Za-z0-9][A-Za-z0-9_\-]{0,80}\.customer\z", RegexOptions.CultureInvariant);

        public static bool FileNameOk(string name)
        {
            return name != null && RxFileName.IsMatch(name);
        }

        static bool IsShare(string path)
        {
            return path.StartsWith(@"\\", StringComparison.Ordinal) && !path.StartsWith(@"\\?\", StringComparison.Ordinal) && !path.StartsWith(@"\\.\", StringComparison.Ordinal);
        }

        public static string FromFile(string exeFolder, string name)
        {
            if (!FileNameOk(name)) throw new ArgumentException("/customer-file takes the name of a .customer file next to TrackVice.exe, such as TrackVice-1a2b3c4d.customer, without a folder.");
            if (string.IsNullOrEmpty(exeFolder)) throw new ArgumentException("TrackVice cannot tell its own folder to read " + name + " from.");
            string path = Path.Combine(exeFolder, name);
            byte[] b;
            using (FileStream f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                // The file must be the one at its path, not one a junction or hard link leads to. On this PC it must also be
                // owned by SYSTEM or the administrators, as a package the task sequence copied is: C:\_SMSTaskSequence can be
                // made by a user before. On a share (content run from the distribution point) the owner is an account of
                // that server, so only the path is checked there.
                if (!FileIdentity.IsPlain(f, path)) throw new ArgumentException(name + " is reached through a link, so it is not read.");
                if (!IsShare(path) && !LogTrust.AdminOwned(f)) throw new ArgumentException(name + " is not owned by SYSTEM or the administrators, so it is not read.");
                if (f.Length > MaxFileBytes) throw new ArgumentException(name + " is too large for a customer code.");
                b = new byte[(int)f.Length];
                int n = 0, r;
                while (n < b.Length && (r = f.Read(b, n, b.Length - n)) > 0) n += r;
                if (n != b.Length) throw new ArgumentException(name + " could not be read whole.");
            }
            string code = new UTF8Encoding(false).GetString(b).Trim('\uFEFF', ' ', '\t', '\r', '\n');
            if (!TsAgentPackage.SafeCode(code)) throw new ArgumentException(name + " does not hold a customer code: " + TsAgentPackage.BadCode);
            return code;
        }
    }
}
