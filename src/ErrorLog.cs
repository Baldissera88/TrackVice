namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Text;

    // A small file on this PC with the errors of the window, so there is something to send after TrackVice ended
    // unexpectedly: %LOCALAPPDATA%\TrackVice\errors.log, at most 256 KB. Each line has the time, the version, the kind
    // of error, its text and the methods it came from. Links, signatures, e-mail addresses, IDs and the names
    // TrackVice knows (customers, devices, users) are taken out before a line is written, as in Report a problem.
    // Nothing is sent anywhere: the person decides whether to send the file.
    public static class ErrorLog
    {
        public const string FileName = "errors.log";
        public const long MaxBytes = 256 * 1024;
        public const string CrashKind = "crash", ErrorKind = "error";
        const int MaxFrames = 12, MaxLine = 3000;

        // Set to another folder in the tests.
        public static string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TrackVice");
        // The names to take out, as Report a problem has them. Set by the window.
        public static Func<IEnumerable<string>> Names;
        static readonly object gate = new object();

        public static string PathOf
        {
            get { return Path.Combine(Folder, FileName); }
        }

        static string OfferedPath
        {
            get { return Path.Combine(Folder, "errors.offered"); }
        }

        // One line for an error, with no line breaks: "InvalidOperationException: text (in A.B < C.D) caused by ...".
        public static string Describe(Exception ex)
        {
            if (ex == null) return "Unknown error";
            StringBuilder b = new StringBuilder();
            int depth = 0;
            for (Exception e = ex; e != null && depth < 4; e = e.InnerException, depth++)
            {
                if (depth > 0) b.Append(" Caused by ");
                b.Append(e.GetType().Name).Append(": ").Append(OneLine(e.Message));
                string at = Frames(e);
                if (at.Length > 0) b.Append(" (in ").Append(at).Append(")");
            }
            IEnumerable<string> names = null;
            try { if (Names != null) names = Names(); } catch (Exception) { names = null; }
            string text;
            try { text = Feedback.Scrub(Secrets.Mask(b.ToString()), names); }
            catch (Exception) { text = ex.GetType().Name + ": the text of the error could not be written."; }
            return text.Length > MaxLine ? text.Substring(0, MaxLine) + "\u2026" : text;
        }

        static string OneLine(string s)
        {
            return (s ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
        }

        // Method names only: no file paths and no arguments.
        static string Frames(Exception e)
        {
            string st = e.StackTrace;
            if (string.IsNullOrEmpty(st)) return "";
            List<string> frames = new List<string>();
            foreach (string line in st.Split('\n'))
            {
                string l = line.Trim();
                if (l.StartsWith("at ", StringComparison.Ordinal)) l = l.Substring(3);
                int paren = l.IndexOf('(');
                if (paren > 0) l = l.Substring(0, paren);
                l = l.Trim();
                if (l.Length == 0 || l.StartsWith("---", StringComparison.Ordinal)) continue;
                frames.Add(l);
                if (frames.Count == MaxFrames) break;
            }
            return string.Join(" < ", frames.ToArray());
        }

        // Never throws: an error while writing the error is dropped.
        public static void Write(string kind, Exception ex, DateTime nowLocal, string version)
        {
            try
            {
                string line = nowLocal.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "  TrackVice " + (version ?? "") + "  " + kind + ": " + Describe(ex);
                lock (gate)
                {
                    Directory.CreateDirectory(Folder);
                    string path = PathOf;
                    // Too large: the newer half stays.
                    if (File.Exists(path) && new FileInfo(path).Length > MaxBytes)
                    {
                        string[] all = File.ReadAllLines(path, Encoding.UTF8);
                        List<string> keep = new List<string>();
                        for (int i = all.Length / 2; i < all.Length; i++) keep.Add(all[i]);
                        File.WriteAllLines(path, keep.ToArray(), new UTF8Encoding(false));
                    }
                    File.AppendAllText(path, line + Environment.NewLine, new UTF8Encoding(false));
                }
            }
            catch (Exception) { }
        }

        // The last line of an unexpected end that was not offered yet, or null.
        public static string PendingCrash()
        {
            try
            {
                lock (gate)
                {
                    string path = PathOf;
                    if (!File.Exists(path) || new FileInfo(path).Length > MaxBytes * 2) return null;
                    string last = null;
                    foreach (string l in File.ReadAllLines(path, Encoding.UTF8))
                        if (l.IndexOf("  " + CrashKind + ": ", StringComparison.Ordinal) > 0) last = l;
                    if (last == null) return null;
                    string offered = File.Exists(OfferedPath) ? File.ReadAllText(OfferedPath, Encoding.UTF8).Trim() : "";
                    return offered == Stamp(last) ? null : last;
                }
            }
            catch (Exception) { return null; }
        }

        static string Stamp(string line)
        {
            return line.Length >= 19 ? line.Substring(0, 19) : line;
        }

        // The start has told the person about it: it is not offered again.
        public static void MarkOffered(string crashLine)
        {
            try
            {
                lock (gate) File.WriteAllText(OfferedPath, Stamp(crashLine ?? ""), new UTF8Encoding(false));
            }
            catch (Exception) { }
        }

        // What the next start says: when it ended, and where the file is.
        public static string OfferText(string crashLine)
        {
            return "TrackVice ended unexpectedly the last time (" + Stamp(crashLine ?? "") + "). A small log of the error is in " + PathOf
                + ". It holds the error and where it came from, with links, IDs and the names TrackVice knows taken out, and nothing was sent. Send the file with Help > Report a problem if you want it looked at.";
        }

        // Added to the box of an error nothing caught.
        public static string BoxNote()
        {
            return "\r\n\r\nThis error was written to " + PathOf + ". TrackVice ends now.";
        }

        // A wall screen starts again once after an unexpected end, so the screen does not stay on an error box. Not a
        // second time in a row: an error that comes back at every start would start TrackVice for ever.
        public const string AfterCrashArg = "--after-crash";

        public static bool ShouldRestart(string[] args)
        {
            if (args == null) return false;
            bool wall = false;
            foreach (string a in args)
            {
                if (string.Equals(a, "--wall", StringComparison.OrdinalIgnoreCase)) wall = true;
                if (string.Equals(a, AfterCrashArg, StringComparison.OrdinalIgnoreCase) || string.Equals(a, "--shot", StringComparison.OrdinalIgnoreCase)) return false;
            }
            return wall;
        }

        // The command line for that restart: the same arguments and the mark, each quoted.
        public static string RestartArgs(string[] args)
        {
            StringBuilder b = new StringBuilder();
            foreach (string a in args) b.Append(AgentControl.Quote(a)).Append(' ');
            b.Append(AfterCrashArg);
            return b.ToString();
        }
    }
}
