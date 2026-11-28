namespace TrackVice
{
    using System;
    using System.Globalization;
    using System.IO;
    using System.Text;

    // The small files TrackVice keeps for this Windows user under %LOCALAPPDATA%\TrackVice: history.json, recent.txt,
    // notes.txt, the names and the references. They are written so that a crash, a full disk or a second TrackVice
    // never leaves half a file, and a file that cannot be read any more is kept aside instead of being overwritten.
    public static class LocalFiles
    {
        public const string BrokenSuffix = ".broken";

        // Writes the text to a new file next to path, makes sure it is on the disk, and then puts it in the place of path
        // in one step (File.Replace on Windows). A reader sees the old file or the new one, never part of one. Throws
        // when it could not be written; the old file is then as it was.
        public static void Write(string path, string text, Encoding encoding)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = path + ".tmp";
            byte[] pre = encoding.GetPreamble(), body = encoding.GetBytes(text ?? "");
            using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                fs.Write(pre, 0, pre.Length);
                fs.Write(body, 0, body.Length);
                fs.Flush(true);
            }
            if (!File.Exists(path))
            {
                File.Move(tmp, path);
                return;
            }
            try { File.Replace(tmp, path, null); }
            catch (PlatformNotSupportedException) { Swap(tmp, path); }
            // A file system without a replace in one step, such as some network shares.
            catch (IOException) { Swap(tmp, path); }
        }

        static void Swap(string tmp, string path)
        {
            File.Delete(path);
            File.Move(tmp, path);
        }

        // The text of path, or null when there is none. When path is missing but a complete new file was left next to it
        // by a TrackVice that stopped between writing and renaming it (2.1.1 and earlier deleted first), that one is
        // taken, once valid says it is whole.
        public static string Read(string path, long maxBytes, Func<string, bool> valid)
        {
            if (File.Exists(path)) return new FileInfo(path).Length > maxBytes ? null : File.ReadAllText(path, Encoding.UTF8);
            string tmp = path + ".tmp";
            if (!File.Exists(tmp) || new FileInfo(tmp).Length > maxBytes) return null;
            string text = File.ReadAllText(tmp, Encoding.UTF8);
            if (valid == null || !valid(text)) return null;
            try { File.Move(tmp, path); } catch (Exception) { }
            return text;
        }

        // Moves a file that could not be read to path.broken-<time>, so the next save starts a new one and the old one is
        // still there for a look by hand. Returns where it went, or null.
        public static string SetAside(string path, DateTime nowUtc)
        {
            try
            {
                if (!File.Exists(path)) return null;
                string to = path + BrokenSuffix + "-" + nowUtc.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
                if (File.Exists(to)) return null;
                File.Move(path, to);
                return to;
            }
            catch (Exception) { return null; }
        }
    }
}
